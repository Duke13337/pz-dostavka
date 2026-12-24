using ClosedXML.Excel;
using Delivery.Core.Entities;
using Delivery.Core.Import;

namespace Delivery.Tests.Import;

public class ExcelImportParserTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
    private readonly ExcelImportParser _parser = new();

    private static string Variant3FilePath =>
        Path.Combine(AppContext.BaseDirectory, "TestData", "Вариант-03-Доставка.xlsx");

    private ImportParseResult ParseVariant3()
    {
        using var stream = File.OpenRead(Variant3FilePath);
        return _parser.Parse(stream, FixedNow);
    }

    private ImportParseResult Parse(Stream stream) => _parser.Parse(stream, FixedNow);

    private static object?[] Slot(string id, string date, string start, string end, string zone, int capacity) =>
        [id, date, start, end, zone, capacity];

    private static object?[] Courier(string id, string zone, int capacity = 5) =>
        [id, $"Курьер {id}", "+7 900 000-00-00", "Вело", zone, capacity];

    private static object?[] Order(
        string id,
        string zone,
        string slotId,
        string? courierId,
        decimal weight = 2.0m,
        decimal amount = 1000m,
        string status = "Новый") =>
        [id, $"Клиент {id}", "ул. Тестовая, 1", zone, slotId, courierId, weight, amount, status];

    private static ImportIssue SingleIssue(IEnumerable<ImportIssue> issues, Func<ImportIssue, bool> predicate) =>
        Assert.Single(issues.Where(predicate).ToList());

    [Fact]
    public void Variant3_RealFile_ReportsExpectedIssuesAndCounts()
    {
        var result = ParseVariant3();

        Assert.Equal(13, result.Slots.Count);
        Assert.Equal(8, result.Couriers.Count);
        Assert.Equal(24, result.Orders.Count);
        Assert.Equal(4, result.IpAccessEntries.Count);

        Assert.Equal(53, result.TotalRows);
        Assert.Equal(49, result.AcceptedRows);
        Assert.Equal(2, result.ErrorCount);
        Assert.Equal(3, result.ConflictCount);
        Assert.Equal(5, result.Issues.Count);

        // К-7: З-1030 (С-201, 09:00–12:00) и З-1031 (С-203, 11:00–14:00) пересекаются 11:00–12:00 — обе строки в конфликты.
        var overlap1030 = SingleIssue(result.Issues, i => i.EntityId == "З-1030");
        Assert.Equal("Заказы", overlap1030.Sheet);
        Assert.Equal(29, overlap1030.RowNumber);
        Assert.Equal(ImportIssueSeverity.Conflict, overlap1030.Severity);
        Assert.Equal(ImportIssueCodes.CourierOverlap, overlap1030.Code);
        Assert.Equal("З-1031", overlap1030.RelatedEntityId);
        Assert.Contains("11:00–12:00", overlap1030.Message);

        var overlap1031 = SingleIssue(result.Issues, i => i.EntityId == "З-1031");
        Assert.Equal(30, overlap1031.RowNumber);
        Assert.Equal(ImportIssueSeverity.Conflict, overlap1031.Severity);
        Assert.Equal(ImportIssueCodes.CourierOverlap, overlap1031.Code);
        Assert.Equal("З-1030", overlap1031.RelatedEntityId);

        // З-1032: курьер К-3 (Юг) на слоте С-301 (Север) — конфликт зоны + ошибка зоны заказа,
        // и строка отсечена по зоне до проверки «курьер занят».
        var z1032 = result.Issues.Where(i => i.EntityId == "З-1032").ToList();
        Assert.Equal(2, z1032.Count);
        Assert.Contains(z1032, i => i.Severity == ImportIssueSeverity.Error && i.Code == ImportIssueCodes.OrderZoneMismatch);
        Assert.Contains(z1032, i => i.Severity == ImportIssueSeverity.Conflict && i.Code == ImportIssueCodes.CourierZoneMismatch);
        Assert.DoesNotContain(z1032, i => i.Code == ImportIssueCodes.CourierOverlap);

        // З-1033: слот С-999 не существует — ошибка слота.
        var z1033 = SingleIssue(result.Issues, i => i.EntityId == "З-1033");
        Assert.Equal(32, z1033.RowNumber);
        Assert.Equal(ImportIssueSeverity.Error, z1033.Severity);
        Assert.Equal(ImportIssueCodes.SlotNotFound, z1033.Code);

        // Никаких других ошибок и конфликтов: К-3 в С-401, стык С-201→С-202 и т. п. — норма.
        Assert.DoesNotContain(result.Issues, i => i.Code == ImportIssueCodes.CourierOverlap && i.EntityId is not ("З-1030" or "З-1031"));
        Assert.DoesNotContain(result.Orders, o => o.Id is "З-1030" or "З-1031" or "З-1032" or "З-1033");

        Assert.Equal(new ImportSheetStats("Заказы", 28, 24, 2, 3), result.SheetStats.Single(s => s.Sheet == "Заказы"));
        Assert.Equal(new ImportSheetStats("Курьеры", 8, 8, 0, 0), result.SheetStats.Single(s => s.Sheet == "Курьеры"));
        Assert.Equal(new ImportSheetStats("Слоты", 13, 13, 0, 0), result.SheetStats.Single(s => s.Sheet == "Слоты"));
        Assert.Equal(new ImportSheetStats("IP-доступ", 4, 4, 0, 0), result.SheetStats.Single(s => s.Sheet == "IP-доступ"));
    }

    [Fact]
    public void Variant3_RealFile_ParsesEntitiesAndIpEntries()
    {
        var result = ParseVariant3();

        var slot = result.Slots.Single(s => s.Id == "С-201");
        Assert.Equal(new DateOnly(2026, 12, 22), slot.Date);
        Assert.Equal(new TimeOnly(9, 0), slot.StartTime);
        Assert.Equal(new TimeOnly(12, 0), slot.EndTime);
        Assert.Equal("Центр", slot.Zone);
        Assert.Equal(4, slot.Capacity);

        var order = result.Orders.Single(o => o.Id == "З-1001");
        Assert.Equal("С-201", order.SlotId);
        Assert.Equal("К-1", order.CourierId);
        Assert.Equal(OrderStatus.InTransit, order.Status);
        Assert.Equal(2.4m, order.WeightKg);
        Assert.Equal(3480m, order.Amount);

        var courier = result.Couriers.Single(c => c.Id == "К-7");
        Assert.Equal("Мельник В. И.", courier.FullName);
        Assert.Equal("Центр", courier.Zone);
        Assert.Equal(5, courier.Capacity);

        var localhost = result.IpAccessEntries.Single(e => e.IpAddress == "127.0.0.1");
        Assert.Equal(IpRole.Admin, localhost.Role);
        Assert.Null(localhost.TtlHours);
        Assert.Null(localhost.ExpiresAt);
        Assert.Equal(FixedNow, localhost.CreatedAt);

        var phone = result.IpAccessEntries.Single(e => e.IpAddress == "192.168.4.25");
        Assert.Equal(IpRole.Client, phone.Role);
        Assert.Equal(24, phone.TtlHours);
        Assert.Equal(FixedNow.AddHours(24), phone.ExpiresAt);

        var denied = result.IpAccessEntries.Single(e => e.IpAddress == "192.168.4.47");
        Assert.Equal(IpRole.Denied, denied.Role);
    }

    [Fact]
    public void AdjacentWindows_AtNoon_AreNotConflict()
    {
        using var stream = TestWorkbooks.Build(
            slots:
            [
                Slot("С-201", "2026-12-22", "09:00", "12:00", "Центр", 4),
                Slot("С-202", "2026-12-22", "12:00", "15:00", "Центр", 4),
            ],
            couriers: [Courier("К-1", "Центр")],
            orders:
            [
                Order("З-1", "Центр", "С-201", "К-1"),
                Order("З-2", "Центр", "С-202", "К-1"),
            ]);

        var result = Parse(stream);

        Assert.Empty(result.Issues);
        Assert.Equal(["З-1", "З-2"], result.Orders.Select(o => o.Id));
        Assert.Equal(0, result.ConflictCount);
    }

    [Fact]
    public void SeveralOrdersInSameSlot_ForSameCourier_AreNotConflict()
    {
        using var stream = TestWorkbooks.Build(
            slots: [Slot("С-401", "2026-12-22", "10:00", "13:00", "Юг", 4)],
            couriers: [Courier("К-3", "Юг")],
            orders:
            [
                Order("З-1", "Юг", "С-401", "К-3"),
                Order("З-2", "Юг", "С-401", "К-3"),
                Order("З-3", "Юг", "С-401", "К-3"),
            ]);

        var result = Parse(stream);

        Assert.Empty(result.Issues);
        Assert.Equal(["З-1", "З-2", "З-3"], result.Orders.Select(o => o.Id));
    }

    [Fact]
    public void CourierZoneConflict_ExcludesOrderFromOverlapCheck()
    {
        // Аналог З-1032: если не отсечь строку по зоне, К-3 «занят» на С-401 (10:00–13:00)
        // и получает лишние конфликты с С-301 (09:00–12:00).
        using var stream = TestWorkbooks.Build(
            slots:
            [
                Slot("С-301", "2026-12-22", "09:00", "12:00", "Север", 3),
                Slot("С-401", "2026-12-22", "10:00", "13:00", "Юг", 4),
            ],
            couriers: [Courier("К-3", "Юг")],
            orders:
            [
                Order("З-1", "Юг", "С-401", "К-3"),
                Order("З-2", "Юг", "С-301", "К-3"),
            ]);

        var result = Parse(stream);

        Assert.Equal(2, result.Issues.Count);
        Assert.DoesNotContain(result.Issues, i => i.Code == ImportIssueCodes.CourierOverlap);
        Assert.Contains(result.Issues, i =>
            i.EntityId == "З-2" && i.Severity == ImportIssueSeverity.Conflict &&
            i.Code == ImportIssueCodes.CourierZoneMismatch);
        Assert.Contains(result.Issues, i =>
            i.EntityId == "З-2" && i.Severity == ImportIssueSeverity.Error &&
            i.Code == ImportIssueCodes.OrderZoneMismatch);
        Assert.Equal(["З-1"], result.Orders.Select(o => o.Id));
    }

    [Fact]
    public void OverlappingWindows_OnSameDay_ProduceConflictsForBothOrders_ButNotOnOtherDay()
    {
        using var stream = TestWorkbooks.Build(
            slots:
            [
                Slot("С-201", "2026-12-22", "09:00", "12:00", "Центр", 4),
                Slot("С-203", "2026-12-22", "11:00", "14:00", "Центр", 4),
                Slot("С-204", "2026-12-23", "09:00", "12:00", "Центр", 4),
            ],
            couriers: [Courier("К-7", "Центр")],
            orders:
            [
                Order("З-1", "Центр", "С-201", "К-7"),
                Order("З-2", "Центр", "С-203", "К-7"),
                Order("З-3", "Центр", "С-204", "К-7"),
            ]);

        var result = Parse(stream);

        Assert.Equal(2, result.Issues.Count);
        Assert.All(result.Issues, i => Assert.Equal(ImportIssueCodes.CourierOverlap, i.Code));
        Assert.All(result.Issues, i => Assert.Equal(ImportIssueSeverity.Conflict, i.Severity));

        var issue1 = SingleIssue(result.Issues, i => i.EntityId == "З-1");
        Assert.Equal("З-2", issue1.RelatedEntityId);
        Assert.Contains("11:00–12:00", issue1.Message);

        var issue2 = SingleIssue(result.Issues, i => i.EntityId == "З-2");
        Assert.Equal("З-1", issue2.RelatedEntityId);

        // З-3 на следующий день не пересекается и принят; конфликтующие строки в базу не попадают.
        Assert.Equal(["З-3"], result.Orders.Select(o => o.Id));
        Assert.Equal(2, result.ConflictCount);
        Assert.Equal(0, result.ErrorCount);
    }

    [Fact]
    public void InvalidOrderFields_AreReportedAsErrors_AndRowsRejected()
    {
        using var stream = TestWorkbooks.Build(
            slots:
            [
                Slot("С-201", "2026-12-22", "09:00", "12:00", "Центр", 4),
                Slot("С-301", "2026-12-22", "09:00", "12:00", "Север", 3),
            ],
            couriers: [Courier("К-1", "Центр")],
            orders:
            [
                Order("З-1", "Центр", "С-201", "К-1", weight: 0m),
                Order("З-2", "Центр", "С-201", "К-1", weight: -3m),
                Order("З-3", "Центр", "С-201", "К-1", status: "Отменён"),
                Order("З-4", "Центр", "С-201", "К-99"),
                Order("З-5", "Центр", "С-201", null),
                Order("З-6", "Юг", "С-201", "К-1", amount: -10m),
                ["З-7", "", "ул. Тестовая, 1", "Центр", "С-201", null, 2.0m, 1000m, "Новый"],
                ["З-8", "Клиент", "ул. Тестовая, 1", "Центр", "С-999", null, 2.0m, 1000m, "Новый"],
            ]);

        var result = Parse(stream);

        ImportIssue IssueOf(string orderId, string code) =>
            SingleIssue(result.Issues, i => i.EntityId == orderId && i.Code == code);

        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-1", ImportIssueCodes.WeightInvalid).Severity);
        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-2", ImportIssueCodes.WeightInvalid).Severity);
        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-3", ImportIssueCodes.StatusInvalid).Severity);
        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-4", ImportIssueCodes.CourierNotFound).Severity);
        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-6", ImportIssueCodes.OrderZoneMismatch).Severity);
        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-6", ImportIssueCodes.AmountInvalid).Severity);
        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-7", ImportIssueCodes.RequiredField).Severity);
        Assert.Equal(ImportIssueSeverity.Error, IssueOf("З-8", ImportIssueCodes.SlotNotFound).Severity);

        Assert.DoesNotContain(result.Issues, i => i.EntityId == "З-5");
        Assert.Equal(["З-5"], result.Orders.Select(o => o.Id));
    }

    [Fact]
    public void InvalidSlots_AreRejected_AndOrdersReferencingThemGetSlotNotFound()
    {
        using var stream = TestWorkbooks.Build(
            slots:
            [
                Slot("С-1", "2026-12-22", "12:00", "12:00", "Центр", 4),
                Slot("С-2", "2026-12-22", "14:00", "12:00", "Центр", 4),
                Slot("С-3", "не дата", "09:00", "12:00", "Центр", 4),
                Slot("С-4", "2026-12-22", "09:00", "12:00", "Центр", 0),
                Slot("С-201", "2026-12-22", "09:00", "12:00", "Центр", 4),
                Slot("С-201", "2026-12-22", "13:00", "15:00", "Центр", 4),
            ],
            couriers: [Courier("К-1", "Центр")],
            orders:
            [
                Order("З-1", "Центр", "С-201", "К-1"),
                Order("З-2", "Центр", "С-3", "К-1"),
                Order("З-3", "Центр", "С-404", null),
            ]);

        var result = Parse(stream);

        Assert.Equal(["С-201"], result.Slots.Select(s => s.Id));
        Assert.Equal(ImportIssueCodes.SlotTimeRangeInvalid, SingleIssue(result.Issues, i => i.EntityId == "С-1").Code);
        Assert.Equal(ImportIssueCodes.SlotTimeRangeInvalid, SingleIssue(result.Issues, i => i.EntityId == "С-2").Code);
        Assert.Equal(ImportIssueCodes.SlotDateInvalid, SingleIssue(result.Issues, i => i.EntityId == "С-3").Code);
        Assert.Equal(ImportIssueCodes.SlotCapacityInvalid, SingleIssue(result.Issues, i => i.EntityId == "С-4").Code);
        Assert.Equal(ImportIssueCodes.DuplicateSlotId, SingleIssue(result.Issues, i => i.EntityId == "С-201").Code);

        Assert.Equal(ImportIssueCodes.SlotNotFound, SingleIssue(result.Issues, i => i.EntityId == "З-2").Code);
        Assert.Equal(ImportIssueCodes.SlotNotFound, SingleIssue(result.Issues, i => i.EntityId == "З-3").Code);
        Assert.Equal(["З-1"], result.Orders.Select(o => o.Id));
        Assert.Equal(0, result.ConflictCount);
    }

    [Fact]
    public void InvalidCouriers_AreRejected_AndOrdersReferencingThemGetCourierNotFound()
    {
        using var stream = TestWorkbooks.Build(
            slots: [Slot("С-201", "2026-12-22", "09:00", "12:00", "Центр", 4)],
            couriers:
            [
                Courier("К-1", "Центр", 0),
                Courier("К-2", "Центр"),
                ["К-2", "Дубль", "+7", "Вело", "Центр", 5],
                ["", "Без ID", "+7", "Вело", "Центр", 5],
            ],
            orders:
            [
                Order("З-1", "Центр", "С-201", "К-1"),
                Order("З-2", "Центр", "С-201", "К-2"),
            ]);

        var result = Parse(stream);

        Assert.Equal(["К-2"], result.Couriers.Select(c => c.Id));
        Assert.Equal(ImportIssueCodes.CourierCapacityInvalid, SingleIssue(result.Issues, i => i.EntityId == "К-1").Code);
        Assert.Equal(ImportIssueCodes.DuplicateCourierId, SingleIssue(result.Issues, i => i.EntityId == "К-2").Code);
        Assert.Contains(result.Issues, i =>
            i.EntityId is null && i.Code == ImportIssueCodes.RequiredField && i.Sheet == "Курьеры");
        Assert.Equal(ImportIssueCodes.CourierNotFound, SingleIssue(result.Issues, i => i.EntityId == "З-1").Code);
        Assert.Equal(["З-2"], result.Orders.Select(o => o.Id));
    }

    [Fact]
    public void IpSheet_ValidatesFormatRoleTtlAndUniqueness_AndKeepsImportingValidRows()
    {
        using var stream = TestWorkbooks.Build(
            slots: [Slot("С-201", "2026-12-22", "09:00", "12:00", "Центр", 4)],
            couriers: [Courier("К-1", "Центр")],
            orders: [Order("З-1", "Центр", "С-201", "К-1")],
            ipEntries:
            [
                ["127.0.0.1", "Администратор", "ВМ (localhost)", "Полный доступ", "—"],
                ["192.168.4.25", "Клиент", "Телефон", "Основной", "24"],
                ["192.168.4.25", "Клиент", "Дубль", "Дубль", "24"],
                ["999.1.1.1", "Клиент", "Ноутбук", "Плохой IP", "24"],
                ["192.168.4.30", "Гость", "Планшет", "Плохая роль", "24"],
                ["192.168.4.31", "Клиент", "Телефон", "Плохой TTL", "0"],
                ["192.168.4.32", "Запрещён", "Ноутбук", "Пример", "—"],
            ]);

        var result = Parse(stream);

        // Ошибки листа IP не мешают импорту остальных листов и валидных IP-строк.
        Assert.Equal(["З-1"], result.Orders.Select(o => o.Id));
        Assert.Equal(["С-201"], result.Slots.Select(s => s.Id));
        Assert.Equal(["К-1"], result.Couriers.Select(c => c.Id));
        Assert.Equal(["127.0.0.1", "192.168.4.25", "192.168.4.32"], result.IpAccessEntries.Select(e => e.IpAddress));

        Assert.Equal(ImportIssueCodes.DuplicateIp, SingleIssue(result.Issues, i => i.Code == ImportIssueCodes.DuplicateIp).Code);
        Assert.Equal(ImportIssueCodes.InvalidIp, SingleIssue(result.Issues, i => i.Code == ImportIssueCodes.InvalidIp).Code);
        Assert.Equal(ImportIssueCodes.IpRoleInvalid, SingleIssue(result.Issues, i => i.Code == ImportIssueCodes.IpRoleInvalid).Code);
        Assert.Equal(ImportIssueCodes.IpTtlInvalid, SingleIssue(result.Issues, i => i.Code == ImportIssueCodes.IpTtlInvalid).Code);
        Assert.Equal(4, result.ErrorCount);
        Assert.Equal(0, result.ConflictCount);

        var phone = result.IpAccessEntries.Single(e => e.IpAddress == "192.168.4.25");
        Assert.Equal(24, phone.TtlHours);
        Assert.Equal(FixedNow.AddHours(24), phone.ExpiresAt);
        Assert.Equal("Телефон", phone.Device);
    }

    [Fact]
    public void NotesAndBlankRows_AreIgnored_AndNativeExcelDateTimesAreParsed()
    {
        using var stream = TestWorkbooks.Build(
            includeSlots: false,
            customize: workbook =>
            {
                var ws = workbook.Worksheets.Add("Слоты");
                ws.Cell(2, 2).SetValue("Вариант 3 · Доставка — интервалы доставки");
                string[] headers = ["ID", "Дата", "Начало", "Конец", "Зона", "Вместимость"];
                for (var i = 0; i < headers.Length; i++) ws.Cell(4, i + 2).SetValue(headers[i]);

                ws.Cell(5, 2).SetValue("С-201");
                ws.Cell(5, 3).SetValue(new DateTime(2026, 12, 22));
                ws.Cell(5, 4).SetValue(new TimeSpan(9, 0, 0));
                ws.Cell(5, 5).SetValue(new TimeSpan(12, 0, 0));
                ws.Cell(5, 6).SetValue("Центр");
                ws.Cell(5, 7).SetValue(4);

                // строка 6 пустая, строка 7 — примечание в одной ячейке
                ws.Cell(7, 2).SetValue("В файле есть строки-конфликты и заказ с несуществующим слотом.");
            });

        var result = Parse(stream);

        Assert.Empty(result.Issues);
        Assert.Equal(1, result.TotalRows);
        var slot = Assert.Single(result.Slots);
        Assert.Equal("С-201", slot.Id);
        Assert.Equal(new DateOnly(2026, 12, 22), slot.Date);
        Assert.Equal(new TimeOnly(9, 0), slot.StartTime);
        Assert.Equal(new TimeOnly(12, 0), slot.EndTime);
    }

    [Fact]
    public void MissingRequiredSheet_ThrowsImportFormatException()
    {
        using var stream = TestWorkbooks.Build(includeSlots: false);

        var error = Assert.Throws<ImportFormatException>(() => Parse(stream));
        Assert.Contains("Слоты", error.Message);
    }

    [Fact]
    public void ImportReservesCapacityOnlyForAcceptedRows()
    {
        using var stream = TestWorkbooks.Build(
            slots: [Slot("С-1", "2026-12-22", "09:00", "12:00", "Центр", 2)],
            couriers: [Courier("К-1", "Центр", 1)],
            orders: [
                Order("З-1", "Центр", "С-1", "К-1"),
                Order("З-2", "Центр", "С-1", "К-1"),
                Order("З-3", "Центр", "С-1", null),
                Order("З-4", "Центр", "С-1", null),
            ], includeIp: false);
        var result = Parse(stream);
        Assert.Equal(new[] { "З-1", "З-3" }, result.Orders.Select(o => o.Id));
        Assert.Contains(result.Issues, i => i.Code == ImportIssueCodes.CourierFull && i.EntityId == "З-2");
        Assert.Contains(result.Issues, i => i.Code == ImportIssueCodes.SlotFull && i.EntityId == "З-4");
    }

    [Fact]
    public void MissingIpSheet_ThreeSheetsFile_ImportsWithoutIpEntries()
    {
        using var stream = TestWorkbooks.Build(
            slots: [Slot("С-201", "2026-12-22", "09:00", "12:00", "Центр", 4)],
            couriers: [],
            orders: [],
            includeIp: false);

        var result = Parse(stream);

        Assert.Empty(result.IpAccessEntries);
        Assert.Equal(3, result.SheetStats.Count);
        Assert.DoesNotContain(result.SheetStats, s => s.Sheet == "IP-доступ");
        var slot = Assert.Single(result.Slots);
        Assert.Equal("С-201", slot.Id);
        Assert.Equal(1, result.TotalRows);
        Assert.Equal(1, result.AcceptedRows);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void GarbageStream_ThrowsImportFormatException()
    {
        using var stream = new MemoryStream("это не Excel"u8.ToArray());

        var error = Assert.Throws<ImportFormatException>(() => Parse(stream));
        Assert.Contains("Excel", error.Message);
    }
}
