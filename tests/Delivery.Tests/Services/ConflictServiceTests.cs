using Delivery.Core.Entities;
using Delivery.Core.Import;
using Delivery.Core.Services;

namespace Delivery.Tests.Services;

public class ConflictServiceTests
{
    private readonly ConflictService _service = new();

    private static readonly DateOnly Day = new(2026, 12, 22);

    private static Slot Slot(string id, string zone, string start, string end, DateOnly? date = null) => new()
    {
        Id = id,
        Date = date ?? Day,
        StartTime = TimeOnly.Parse(start),
        EndTime = TimeOnly.Parse(end),
        Zone = zone,
        Capacity = 4,
    };

    private static Courier Courier(string id, string zone, int capacity = 5) => new()
    {
        Id = id,
        FullName = $"Курьер {id}",
        Phone = "+7 900 000-00-00",
        Transport = "Вело",
        Zone = zone,
        Capacity = capacity,
    };

    private static Order Order(string id, string zone, string slotId, string? courierId) => new()
    {
        Id = id,
        ClientName = $"Клиент {id}",
        Address = "ул. Тестовая, 1",
        Zone = zone,
        SlotId = slotId,
        CourierId = courierId,
        WeightKg = 2m,
        Amount = 1000m,
        Status = OrderStatus.Assembled,
    };

    private static AssignmentCheckResult Check(
        ConflictService service,
        Order order,
        string? courierId,
        string slotId,
        IReadOnlyCollection<Slot> slots,
        IReadOnlyCollection<Courier> couriers,
        IReadOnlyCollection<Order> orders) =>
        service.CheckAssignment(order.Id, order.Zone, courierId, slotId, slots, couriers, orders);

    [Fact]
    public void MovingToFullSlotIsRejectedButCurrentOrderCanStay()
    {
        var slot = Slot("С-301", "Север", "09:00", "12:00");
        slot.Capacity = 1;
        var existing = Order("З-1", "Север", slot.Id, null);
        var moving = Order("З-2", "Север", "С-302", null);
        var rejected = Check(_service, moving, null, slot.Id, [slot], [], [existing, moving]);
        Assert.Equal(ConflictKind.SlotFull, Assert.Single(rejected.Conflicts).Kind);
        Assert.False(Check(_service, existing, null, slot.Id, [slot], [], [existing, moving]).HasConflicts);
    }

    [Fact]
    public void CourierCapacityCountsOnlyActiveOrdersAndExcludesCurrentOrder()
    {
        var slot = Slot("С-201", "Центр", "09:00", "12:00");
        var courier = Courier("К-1", "Центр", 1);
        var existing = Order("З-1", "Центр", slot.Id, courier.Id);
        var target = Order("З-2", "Центр", slot.Id, null);
        AssignmentCheckResult Assign(Order order) =>
            Check(_service, order, courier.Id, slot.Id, [slot], [courier], [existing, target]);

        Assert.Equal(ConflictKind.CourierFull, Assert.Single(Assign(target).Conflicts).Kind);
        Assert.False(Assign(existing).HasConflicts);
        existing.Status = OrderStatus.Delivered;
        Assert.False(Assign(target).HasConflicts);
    }

    [Fact]
    public void FreeCourier_WithMatchingZone_IsAssignedWithoutConflicts()
    {
        var slots = new[] { Slot("С-203", "Центр", "11:00", "14:00") };
        var couriers = new[] { Courier("К-7", "Центр") };
        var order = Order("З-1009", "Центр", "С-203", null);
        var orders = new[] { order };

        var result = Check(_service, order, "К-7", "С-203", slots, couriers, orders);

        Assert.False(result.HasConflicts);
        Assert.Equal("К-7", result.Courier?.Id);
        Assert.Equal("С-203", result.Slot?.Id);
    }

    [Fact]
    public void CourierBusy_WhenWindowsOverlapInSameDay_ReturnsConflictWithRelatedOrder()
    {
        var slots = new[]
        {
            Slot("С-201", "Центр", "09:00", "12:00"),
            Slot("С-202", "Центр", "12:00", "15:00"),
            Slot("С-203", "Центр", "11:00", "14:00"),
        };
        var couriers = new[] { Courier("К-1", "Центр"), Courier("К-7", "Центр") };
        var existing1 = Order("З-1001", "Центр", "С-201", "К-1");
        var existing2 = Order("З-1008", "Центр", "С-202", "К-1");
        var target = Order("З-1009", "Центр", "С-203", null);
        var orders = new[] { existing1, existing2, target };

        var result = Check(_service, target, "К-1", "С-203", slots, couriers, orders);

        Assert.True(result.HasConflicts);
        var conflicts = result.Conflicts.Where(c => c.Kind == ConflictKind.CourierBusy).ToList();
        Assert.Equal(2, conflicts.Count);
        Assert.Contains(conflicts, c => c.RelatedEntityId == "З-1001" && c.Message.Contains("09:00–12:00"));
        Assert.Contains(conflicts, c => c.RelatedEntityId == "З-1008" && c.Message.Contains("12:00–15:00"));
        Assert.All(conflicts, c => Assert.Equal(ImportIssueCodes.CourierOverlap, c.Code));
        Assert.All(conflicts, c => Assert.Equal(ImportIssueSeverity.Conflict, c.Severity));
    }

    [Fact]
    public void AdjacentWindows_AtNoon_AreNotCourierBusyConflict()
    {
        var slots = new[]
        {
            Slot("С-201", "Центр", "09:00", "12:00"),
            Slot("С-202", "Центр", "12:00", "15:00"),
        };
        var couriers = new[] { Courier("К-1", "Центр") };
        var existing = Order("З-1001", "Центр", "С-201", "К-1");
        var target = Order("З-1008", "Центр", "С-202", null);
        var orders = new[] { existing, target };

        var result = Check(_service, target, "К-1", "С-202", slots, couriers, orders);

        Assert.False(result.HasConflicts);
    }

    [Fact]
    public void SeveralOrdersInSameSlot_AreNotCourierBusyConflict()
    {
        var slots = new[] { Slot("С-401", "Юг", "10:00", "13:00") };
        var couriers = new[] { Courier("К-3", "Юг") };
        var existing = Order("З-1005", "Юг", "С-401", "К-3");
        var target = Order("З-1006", "Юг", "С-401", null);
        var orders = new[] { existing, target };

        var result = Check(_service, target, "К-3", "С-401", slots, couriers, orders);

        Assert.False(result.HasConflicts);
    }

    [Fact]
    public void CourierZoneMismatch_IsConflict_AndSkipsCourierBusyCheck()
    {
        var slots = new[]
        {
            Slot("С-301", "Север", "09:00", "12:00"),
            Slot("С-401", "Юг", "10:00", "13:00"),
        };
        var couriers = new[] { Courier("К-3", "Юг") };
        var existing = Order("З-1005", "Юг", "С-401", "К-3");
        var target = Order("З-1004", "Север", "С-301", null);
        var orders = new[] { existing, target };

        var result = Check(_service, target, "К-3", "С-301", slots, couriers, orders);

        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(ConflictKind.CourierZoneMismatch, conflict.Kind);
        Assert.Equal(ImportIssueCodes.CourierZoneMismatch, conflict.Code);
        Assert.Equal(ImportIssueSeverity.Conflict, conflict.Severity);
        Assert.DoesNotContain(result.Conflicts, c => c.Kind == ConflictKind.CourierBusy);
    }

    [Fact]
    public void OrderZoneMismatch_IsError_AndSkipsCourierBusyCheck()
    {
        var slots = new[]
        {
            Slot("С-301", "Север", "09:00", "12:00"),
            Slot("С-402", "Юг", "09:00", "12:00"),
        };
        var couriers = new[] { Courier("К-4", "Север") };
        var existing = Order("З-1003", "Север", "С-301", "К-4");
        var target = Order("З-1004", "Юг", "С-301", null);
        var orders = new[] { existing, target };

        var result = Check(_service, target, "К-4", "С-301", slots, couriers, orders);

        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(ConflictKind.OrderZoneMismatch, conflict.Kind);
        Assert.Equal(ImportIssueCodes.OrderZoneMismatch, conflict.Code);
        Assert.Equal(ImportIssueSeverity.Error, conflict.Severity);
        Assert.DoesNotContain(result.Conflicts, c => c.Kind == ConflictKind.CourierBusy);
    }

    [Fact]
    public void MissingSlot_ReturnsSlotNotFoundError()
    {
        var slots = new[] { Slot("С-201", "Центр", "09:00", "12:00") };
        var couriers = new[] { Courier("К-7", "Центр") };
        var target = Order("З-1033", "Центр", "С-999", null);
        var orders = new[] { target };

        var result = Check(_service, target, "К-7", "С-999", slots, couriers, orders);

        Assert.Null(result.Slot);
        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(ConflictKind.SlotNotFound, conflict.Kind);
        Assert.Equal(ImportIssueCodes.SlotNotFound, conflict.Code);
        Assert.Equal(ImportIssueSeverity.Error, conflict.Severity);
    }

    [Fact]
    public void MissingCourier_ReturnsCourierNotFoundError()
    {
        var slots = new[] { Slot("С-201", "Центр", "09:00", "12:00") };
        var couriers = new[] { Courier("К-7", "Центр") };
        var target = Order("З-1009", "Центр", "С-201", null);
        var orders = new[] { target };

        var result = Check(_service, target, "К-99", "С-201", slots, couriers, orders);

        Assert.Null(result.Courier);
        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(ConflictKind.CourierNotFound, conflict.Kind);
        Assert.Equal(ImportIssueCodes.CourierNotFound, conflict.Code);
    }

    [Fact]
    public void ReassigningSameCourierToCurrentOrder_DoesNotConflictWithItself()
    {
        var slots = new[] { Slot("С-203", "Центр", "11:00", "14:00") };
        var couriers = new[] { Courier("К-7", "Центр") };
        var order = Order("З-1009", "Центр", "С-203", "К-7");
        var orders = new[] { order };

        var result = Check(_service, order, "К-7", "С-203", slots, couriers, orders);

        Assert.False(result.HasConflicts);
    }

    [Fact]
    public void MovingAssignedOrderToOverlappingSlot_DetectsBusyWithAnotherOrder()
    {
        var slots = new[]
        {
            Slot("С-202", "Центр", "12:00", "15:00"),
            Slot("С-203", "Центр", "11:00", "14:00"),
            Slot("С-205", "Центр", "10:00", "13:00"),
        };
        var couriers = new[] { Courier("К-7", "Центр") };
        var existing = Order("З-1008", "Центр", "С-202", "К-7");
        var moving = Order("З-1009", "Центр", "С-203", "К-7");
        var orders = new[] { existing, moving };

        var result = Check(_service, moving, "К-7", "С-205", slots, couriers, orders);

        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(ConflictKind.CourierBusy, conflict.Kind);
        Assert.Equal("З-1008", conflict.RelatedEntityId);
        Assert.Contains("12:00–13:00", conflict.Message);
    }

    [Fact]
    public void MovingAssignedOrderToFreeAdjacentSlot_HasNoConflicts()
    {
        var slots = new[]
        {
            Slot("С-201", "Центр", "09:00", "12:00"),
            Slot("С-202", "Центр", "12:00", "15:00"),
            Slot("С-203", "Центр", "11:00", "14:00"),
        };
        var couriers = new[] { Courier("К-7", "Центр") };
        var existing = Order("З-1008", "Центр", "С-202", "К-7");
        var moving = Order("З-1009", "Центр", "С-203", "К-7");
        var orders = new[] { existing, moving };

        var result = Check(_service, moving, "К-7", "С-201", slots, couriers, orders);

        Assert.False(result.HasConflicts);
        Assert.Equal("С-201", result.Slot?.Id);
    }
}
