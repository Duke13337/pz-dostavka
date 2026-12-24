using Delivery.Core.Entities;
using Delivery.Core.Import;

namespace Delivery.Core.Services;

/// <summary>Вид конфликта назначения курьера на слот.</summary>
public enum ConflictKind
{
    SlotNotFound,
    CourierNotFound,
    OrderNotFound,
    CourierBusy,
    SlotFull,
    CourierFull,
    OrderZoneMismatch,
    CourierZoneMismatch,
}

/// <summary>Одно объяснимое замечание сервиса конфликтов.</summary>
public sealed record Conflict(
    ConflictKind Kind,
    string Code,
    string Message,
    string? RelatedEntityId = null)
{
    /// <summary>Для отчёта импорта: занятость, лимиты и зона курьера — конфликты, остальное — ошибка строки.</summary>
    public ImportIssueSeverity Severity => Kind is ConflictKind.CourierBusy or ConflictKind.CourierZoneMismatch
        or ConflictKind.SlotFull or ConflictKind.CourierFull
        ? ImportIssueSeverity.Conflict
        : ImportIssueSeverity.Error;
}

/// <summary>Принятая строка импорта для проверки пересечения окон курьера.</summary>
public sealed record OrderSlotAssignment(int RowNumber, Order Order, Slot Slot);

/// <summary>Найденное пересечение окон у одного курьера (обе строки попадают в отчёт конфликтов).</summary>
public sealed record CourierOverlapConflict(
    OrderSlotAssignment First,
    OrderSlotAssignment Second,
    TimeOnly OverlapStart,
    TimeOnly OverlapEnd,
    string FirstMessage,
    string SecondMessage);

/// <summary>Результат проверки назначения: разрешённые слот/курьер и список конфликтов до записи в БД.</summary>
public sealed record AssignmentCheckResult(
    Slot? Slot,
    Courier? Courier,
    IReadOnlyList<Conflict> Conflicts)
{
    public bool HasConflicts => Conflicts.Count > 0;
}

/// <summary>
/// Сервис конфликтов варианта «Доставка»: курьер занят, зона не совпадает, слот не существует.
/// Не пишет в БД — возвращает список конфликтов вызывающему коду до сохранения назначения.
/// </summary>
public sealed class ConflictService
{
    /// <summary>Короткое название вида конфликта для интерфейса и пояснений.</summary>
    public static string Describe(ConflictKind kind) => kind switch
    {
        ConflictKind.SlotNotFound => "Слот не существует",
        ConflictKind.CourierNotFound => "Курьер не найден",
        ConflictKind.OrderNotFound => "Заказ не найден",
        ConflictKind.SlotFull => ImportIssueCodes.Describe(ImportIssueCodes.SlotFull),
        ConflictKind.CourierFull => ImportIssueCodes.Describe(ImportIssueCodes.CourierFull),
        ConflictKind.CourierBusy => "Курьер занят",
        ConflictKind.OrderZoneMismatch => "Зона заказа не совпадает",
        ConflictKind.CourierZoneMismatch => "Зона курьера не совпадает",
        _ => kind.ToString(),
    };

    // В слоте считаем все заказы, у курьера — только активные, как в диспетчерской.
    public static IReadOnlyList<Conflict> CheckCapacity(
        Slot slot, int slotLoad, Courier? courier, int courierLoad, OrderStatus status)
    {
        var issues = new List<Conflict>();
        if (slotLoad >= slot.Capacity)
            issues.Add(new Conflict(ConflictKind.SlotFull, ImportIssueCodes.SlotFull,
                $"В слоте «{slot.Id}» уже {slotLoad} из {slot.Capacity} заказов.", slot.Id));
        if (courier is not null && status != OrderStatus.Delivered && courierLoad >= courier.Capacity)
            issues.Add(new Conflict(ConflictKind.CourierFull, ImportIssueCodes.CourierFull,
                $"У курьера «{courier.Id}» уже {courierLoad} из {courier.Capacity} активных заказов.", courier.Id));
        return issues;
    }

    /// <summary>Проверка зон строки импорта: заказ ↔ слот (ошибка) и курьер ↔ слот (конфликт).</summary>
    public IReadOnlyList<Conflict> CheckImportZones(string orderZone, Slot slot, Courier? courier)
    {
        var conflicts = new List<Conflict>();

        if (!string.IsNullOrWhiteSpace(orderZone) && !SameZone(orderZone, slot.Zone))
        {
            conflicts.Add(new Conflict(
                ConflictKind.OrderZoneMismatch,
                ImportIssueCodes.OrderZoneMismatch,
                $"Зона заказа «{orderZone}» не совпадает с зоной слота «{slot.Id}» («{slot.Zone}»).",
                slot.Id));
        }

        if (courier is not null && !SameZone(courier.Zone, slot.Zone))
        {
            conflicts.Add(new Conflict(
                ConflictKind.CourierZoneMismatch,
                ImportIssueCodes.CourierZoneMismatch,
                $"Курьер «{courier.Id}» обслуживает зону «{courier.Zone}», а слот «{slot.Id}» относится к зоне «{slot.Zone}».",
                slot.Id));
        }

        return conflicts;
    }

    /// <summary>
    /// Пакетная проверка «курьер занят» для принятых строк импорта. Несколько заказов в одном слоте — норма;
    /// окна сравниваются как полуоткрытые интервалы [начало, конец) в пределах одного дня.
    /// </summary>
    public IReadOnlyList<CourierOverlapConflict> FindCourierOverlaps(IEnumerable<OrderSlotAssignment> assignments)
    {
        var result = new List<CourierOverlapConflict>();

        var groups = assignments
            .Where(a => !string.IsNullOrWhiteSpace(a.Order.CourierId))
            .GroupBy(a => a.Order.CourierId!, StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var list = group.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                for (var j = i + 1; j < list.Count; j++)
                {
                    var first = list[i];
                    var second = list[j];

                    // Несколько заказов в одном слоте — норма.
                    if (string.Equals(first.Slot.Id, second.Slot.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!ScheduleFormat.Overlaps(first.Slot, second.Slot)) continue;

                    var overlapStart = first.Slot.StartTime > second.Slot.StartTime
                        ? first.Slot.StartTime
                        : second.Slot.StartTime;
                    var overlapEnd = first.Slot.EndTime < second.Slot.EndTime
                        ? first.Slot.EndTime
                        : second.Slot.EndTime;
                    var overlapText = $"{ScheduleFormat.Date(first.Slot.Date)}, {ScheduleFormat.Time(overlapStart)}–{ScheduleFormat.Time(overlapEnd)}";
                    var courierId = first.Order.CourierId;

                    var firstMessage =
                        $"Курьер «{courierId}» уже назначен на заказ «{second.Order.Id}» (слот «{second.Slot.Id}», {ScheduleFormat.Window(second.Slot)}). Пересечение окон: {overlapText}.";
                    var secondMessage =
                        $"Курьер «{courierId}» уже назначен на заказ «{first.Order.Id}» (слот «{first.Slot.Id}», {ScheduleFormat.Window(first.Slot)}). Пересечение окон: {overlapText}.";

                    result.Add(new CourierOverlapConflict(
                        first,
                        second,
                        overlapStart,
                        overlapEnd,
                        firstMessage,
                        secondMessage));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Проверка назначения курьера и/или переноса заказа в другой слот.
    /// Возвращает список конфликтов до записи в БД: слот не существует, курьер не найден,
    /// зона заказа/курьера не совпадает с зоной слота, курьер занят на пересекающемся окне.
    /// </summary>
    public AssignmentCheckResult CheckAssignment(
        string orderId,
        string orderZone,
        string? newCourierId,
        string? newSlotId,
        IReadOnlyCollection<Slot> slots,
        IReadOnlyCollection<Courier> couriers,
        IReadOnlyCollection<Order> orders)
    {
        var conflicts = new List<Conflict>();
        var slotById = slots.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        var courierById = couriers.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);

        var normalizedSlotId = string.IsNullOrWhiteSpace(newSlotId) ? null : newSlotId.Trim();
        var slot = normalizedSlotId is not null && slotById.TryGetValue(normalizedSlotId, out var foundSlot)
            ? foundSlot
            : null;

        var normalizedCourierId = string.IsNullOrWhiteSpace(newCourierId) ? null : newCourierId.Trim();
        Courier? courier = null;
        if (normalizedCourierId is not null && !courierById.TryGetValue(normalizedCourierId, out courier))
        {
            conflicts.Add(new Conflict(
                ConflictKind.CourierNotFound,
                ImportIssueCodes.CourierNotFound,
                $"Курьер «{normalizedCourierId}» не найден."));
        }

        if (slot is null)
        {
            conflicts.Add(new Conflict(
                ConflictKind.SlotNotFound,
                ImportIssueCodes.SlotNotFound,
                normalizedSlotId is null
                    ? "Слот не указан."
                    : $"Слот «{normalizedSlotId}» не существует.",
                normalizedSlotId));
            return new AssignmentCheckResult(null, courier, conflicts);
        }

        var hasZoneIssue = false;

        if (!SameZone(orderZone, slot.Zone))
        {
            conflicts.Add(new Conflict(
                ConflictKind.OrderZoneMismatch,
                ImportIssueCodes.OrderZoneMismatch,
                $"Зона заказа «{orderZone}» не совпадает с зоной слота «{slot.Id}» («{slot.Zone}»).",
                slot.Id));
            hasZoneIssue = true;
        }

        if (courier is not null && !SameZone(courier.Zone, slot.Zone))
        {
            conflicts.Add(new Conflict(
                ConflictKind.CourierZoneMismatch,
                ImportIssueCodes.CourierZoneMismatch,
                $"Курьер «{courier.Id}» обслуживает зону «{courier.Zone}», а слот «{slot.Id}» относится к зоне «{slot.Zone}».",
                slot.Id));
            hasZoneIssue = true;
        }

        if (!hasZoneIssue)
        {
            var current = orders.FirstOrDefault(o => string.Equals(o.Id, orderId, StringComparison.OrdinalIgnoreCase));
            var others = orders.Where(o => !string.Equals(o.Id, orderId, StringComparison.OrdinalIgnoreCase));
            var slotLoad = others.Count(o => string.Equals(o.SlotId, slot.Id, StringComparison.OrdinalIgnoreCase));
            var courierLoad = courier is null ? 0 : others.Count(o => o.Status != OrderStatus.Delivered &&
                string.Equals(o.CourierId, courier.Id, StringComparison.OrdinalIgnoreCase));
            conflicts.AddRange(CheckCapacity(slot, slotLoad, courier, courierLoad, current?.Status ?? OrderStatus.New));
        }

        // Строки с несовпадением зоны отсекаются по зоне до проверки «курьер занят» (как при импорте).
        if (courier is not null && !hasZoneIssue)
        {
            foreach (var other in orders)
            {
                if (string.Equals(other.Id, orderId, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrWhiteSpace(other.CourierId)) continue;
                if (!string.Equals(other.CourierId, courier.Id, StringComparison.OrdinalIgnoreCase)) continue;

                // Несколько заказов в одном слоте — норма.
                if (string.Equals(other.SlotId, slot.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (!slotById.TryGetValue(other.SlotId, out var otherSlot)) continue;
                if (!ScheduleFormat.Overlaps(slot, otherSlot)) continue;

                conflicts.Add(new Conflict(
                    ConflictKind.CourierBusy,
                    ImportIssueCodes.CourierOverlap,
                    $"Курьер «{courier.Id}» уже назначен на заказ «{other.Id}» (слот «{otherSlot.Id}», {ScheduleFormat.Window(otherSlot)}). Пересечение окон: {ScheduleFormat.OverlapText(slot, otherSlot)}.",
                    other.Id));
            }
        }

        return new AssignmentCheckResult(slot, courier, conflicts);
    }

    private static bool SameZone(string? first, string? second) =>
        string.Equals(first?.Trim(), second?.Trim(), StringComparison.OrdinalIgnoreCase);
}
