using ClosedXML.Excel;
using Delivery.Core.Entities;

namespace Delivery.Core.Import;

public sealed partial class ExcelImportParser
{
    private static readonly Dictionary<string, OrderStatus> StatusMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Новый"] = OrderStatus.New,
        ["Собран"] = OrderStatus.Assembled,
        ["В пути"] = OrderStatus.InTransit,
        ["Доставлен"] = OrderStatus.Delivered,
    };

    private sealed class OrderCandidate
    {
        public required Order Order { get; init; }

        public required int RowNumber { get; init; }

        public Slot? Slot { get; init; }

        public Courier? Courier { get; init; }
    }

    private static SheetOutcome<Order> ParseOrders(
        IXLWorksheet ws,
        IReadOnlyCollection<Slot> slots,
        IReadOnlyCollection<Courier> couriers)
    {
        var outcome = new SheetOutcome<Order>();
        var layout = LocateTable(ws, "ID");
        var idCol = FindColumn(layout, ws.Name, "ID");
        var clientCol = FindColumn(layout, ws.Name, "Клиент");
        var addressCol = FindColumn(layout, ws.Name, "Адрес");
        var zoneCol = FindColumn(layout, ws.Name, "Зона");
        var slotCol = FindColumn(layout, ws.Name, "Слот (ID)", "Слот");
        var courierCol = FindColumn(layout, ws.Name, "Курьер (ID)", "Курьер");
        var weightCol = FindColumn(layout, ws.Name, "Вес");
        var amountCol = FindColumn(layout, ws.Name, "Сумма");
        var statusCol = FindColumn(layout, ws.Name, "Статус");
        int[] mapped = [idCol, clientCol, addressCol, zoneCol, slotCol, courierCol, weightCol, amountCol, statusCol];

        var slotById = slots.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        var courierById = couriers.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? layout.HeaderRow;
        var seenIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var accepted = new List<OrderCandidate>();

        for (var rowNumber = layout.HeaderRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var orderId = ExcelCellReader.ReadText(ws.Cell(rowNumber, idCol));
            if (!IsDataRow(ws, rowNumber, mapped, orderId, OrderIdPrefix)) continue;

            outcome.TotalRows++;
            var issues = new List<ImportIssue>();

            // 1. Идентификатор заказа.
            if (orderId.Length == 0)
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «ID»."));
            }
            else
            {
                if (orderId.Length > 20)
                {
                    issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.FieldTooLong,
                        "Идентификатор заказа длиннее 20 символов."));
                }

                if (!LooksLikeId(orderId, OrderIdPrefix))
                {
                    issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.InvalidId,
                        $"Идентификатор заказа «{orderId}» не соответствует формату «З-<номер>»."));
                }

                if (seenIds.TryGetValue(orderId, out var firstRow))
                {
                    issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.DuplicateOrderId,
                        $"Заказ «{orderId}» уже встречается в листе (строка {firstRow})."));
                }
                else
                {
                    seenIds[orderId] = rowNumber;
                }
            }

            // 2. Обязательные текстовые поля и числовые атрибуты заказа.
            var clientName = ReadRequiredText(ws.Cell(rowNumber, clientCol), "Клиент", 200, ws.Name, rowNumber, orderId, issues);
            var address = ReadRequiredText(ws.Cell(rowNumber, addressCol), "Адрес", 300, ws.Name, rowNumber, orderId, issues);
            var zone = ReadRequiredText(ws.Cell(rowNumber, zoneCol), "Зона", 50, ws.Name, rowNumber, orderId, issues);

            var weightOk = ExcelCellReader.TryReadDecimal(ws.Cell(rowNumber, weightCol), out var weight) && weight > 0m;
            if (!weightOk)
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.WeightInvalid,
                    "Вес должен быть числом больше 0."));
            }

            var amountOk = ExcelCellReader.TryReadDecimal(ws.Cell(rowNumber, amountCol), out var amount) && amount >= 0m;
            if (!amountOk)
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.AmountInvalid,
                    "Сумма должна быть числом не меньше 0."));
            }

            var statusText = ExcelCellReader.ReadText(ws.Cell(rowNumber, statusCol));
            OrderStatus status = default;
            var statusOk = statusText.Length > 0 && StatusMap.TryGetValue(statusText, out status);
            if (statusText.Length == 0)
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «Статус»."));
            }
            else if (!statusOk)
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.StatusInvalid,
                    $"Недопустимый статус «{statusText}». Допустимые значения: Новый, Собран, В пути, Доставлен."));
            }

            // 3. Слот заказа должен существовать в листе «Слоты».
            var slotIdText = ExcelCellReader.ReadText(ws.Cell(rowNumber, slotCol));
            Slot? slot = null;
            if (slotIdText.Length == 0)
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.SlotNotFound,
                    "Слот не указан."));
            }
            else if (slotIdText.Length > 20)
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.FieldTooLong,
                    "Поле «Слот (ID)» длиннее 20 символов."));
            }
            else if (!slotById.TryGetValue(slotIdText, out slot))
            {
                issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.SlotNotFound,
                    $"Слот «{slotIdText}» не найден в листе «Слоты».", slotIdText));
            }

            // 4. Курьер необязателен, но если указан — должен существовать в листе «Курьеры».
            var courierIdText = ExcelCellReader.ReadText(ws.Cell(rowNumber, courierCol));
            Courier? courier = null;
            if (courierIdText.Length > 0)
            {
                if (courierIdText.Length > 20)
                {
                    issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.FieldTooLong,
                        "Поле «Курьер (ID)» длиннее 20 символов."));
                }
                else if (!courierById.TryGetValue(courierIdText, out courier))
                {
                    issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.CourierNotFound,
                        $"Курьер «{courierIdText}» не найден в листе «Курьеры».", courierIdText));
                }
            }

            // 5. Проверки зон: заказ обязан совпадать со слотом (ошибка), курьер — со слотом (конфликт).
            if (slot is not null)
            {
                if (zone.Length > 0 && !string.Equals(zone, slot.Zone, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Error, ImportIssueCodes.OrderZoneMismatch,
                        $"Зона заказа «{zone}» не совпадает с зоной слота «{slot.Id}» («{slot.Zone}»).", slot.Id));
                }

                if (courier is not null && !string.Equals(courier.Zone, slot.Zone, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(Issue(ws.Name, rowNumber, orderId, ImportIssueSeverity.Conflict, ImportIssueCodes.CourierZoneMismatch,
                        $"Курьер «{courier.Id}» обслуживает зону «{courier.Zone}», а слот «{slot.Id}» относится к зоне «{slot.Zone}».",
                        slot.Id));
                }
            }

            if (issues.Count > 0)
            {
                outcome.Issues.AddRange(issues);
                continue;
            }

            var order = new Order
            {
                Id = orderId,
                ClientName = clientName,
                Address = address,
                Zone = zone,
                SlotId = slot!.Id,
                Slot = null,
                CourierId = courier?.Id,
                Courier = null,
                WeightKg = weight,
                Amount = amount,
                Status = status,
            };
            accepted.Add(new OrderCandidate { Order = order, RowNumber = rowNumber, Slot = slot, Courier = courier });
        }

        // 6. Конфликт «курьер занят»: только среди полностью корректных строк, где курьер совпадает
        //    со слотом по зоне (строки с конфликтом зоны отсекаются раньше и в проверку не попадают).
        var conflictedRows = new HashSet<int>();
        var candidatesByCourier = accepted
            .Where(c => c.Slot is not null && c.Courier is not null)
            .GroupBy(c => c.Courier!.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var group in candidatesByCourier)
        {
            var list = group.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                for (var j = i + 1; j < list.Count; j++)
                {
                    var a = list[i];
                    var b = list[j];
                    var slotA = a.Slot!;
                    var slotB = b.Slot!;

                    // Несколько заказов в одном слоте — норма.
                    if (string.Equals(slotA.Id, slotB.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    if (slotA.Date != slotB.Date) continue;

                    // Окна полуоткрытые [начало, конец): стык 12:00–12:00 пересечением не является.
                    if (slotA.StartTime >= slotB.EndTime || slotB.StartTime >= slotA.EndTime) continue;

                    var overlapStart = slotA.StartTime > slotB.StartTime ? slotA.StartTime : slotB.StartTime;
                    var overlapEnd = slotA.EndTime < slotB.EndTime ? slotA.EndTime : slotB.EndTime;
                    var overlapText = $"{DmY(slotA.Date)}, {Hm(overlapStart)}–{Hm(overlapEnd)}";

                    outcome.Issues.Add(Issue(ws.Name, a.RowNumber, a.Order.Id, ImportIssueSeverity.Conflict,
                        ImportIssueCodes.CourierOverlap,
                        $"Курьер «{a.Order.CourierId}» уже назначен на заказ «{b.Order.Id}» (слот «{slotB.Id}», {FormatWindow(slotB)}). Пересечение окон: {overlapText}.",
                        b.Order.Id));
                    outcome.Issues.Add(Issue(ws.Name, b.RowNumber, b.Order.Id, ImportIssueSeverity.Conflict,
                        ImportIssueCodes.CourierOverlap,
                        $"Курьер «{b.Order.CourierId}» уже назначен на заказ «{a.Order.Id}» (слот «{slotA.Id}», {FormatWindow(slotA)}). Пересечение окон: {overlapText}.",
                        a.Order.Id));

                    conflictedRows.Add(a.RowNumber);
                    conflictedRows.Add(b.RowNumber);
                }
            }
        }

        foreach (var candidate in accepted)
        {
            if (!conflictedRows.Contains(candidate.RowNumber)) outcome.Items.Add(candidate.Order);
        }

        return outcome;
    }
}
