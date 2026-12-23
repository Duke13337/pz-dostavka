using ClosedXML.Excel;
using Delivery.Core.Entities;

namespace Delivery.Core.Import;

public sealed partial class ExcelImportParser
{
    private static SheetOutcome<Slot> ParseSlots(IXLWorksheet ws)
    {
        var outcome = new SheetOutcome<Slot>();
        var layout = LocateTable(ws, "ID");
        var idCol = FindColumn(layout, ws.Name, "ID");
        var dateCol = FindColumn(layout, ws.Name, "Дата");
        var startCol = FindColumn(layout, ws.Name, "Начало");
        var endCol = FindColumn(layout, ws.Name, "Конец");
        var zoneCol = FindColumn(layout, ws.Name, "Зона");
        var capacityCol = FindColumn(layout, ws.Name, "Вместимость");
        int[] mapped = [idCol, dateCol, startCol, endCol, zoneCol, capacityCol];

        var lastRow = ws.LastRowUsed()?.RowNumber() ?? layout.HeaderRow;
        var seenIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var rowNumber = layout.HeaderRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var id = ExcelCellReader.ReadText(ws.Cell(rowNumber, idCol));
            if (!IsDataRow(ws, rowNumber, mapped, id, SlotIdPrefix)) continue;

            outcome.TotalRows++;
            var issues = new List<ImportIssue>();

            if (id.Length == 0)
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «ID»."));
            }
            else
            {
                if (id.Length > 20)
                {
                    issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.FieldTooLong,
                        "Идентификатор слота длиннее 20 символов."));
                }

                if (!LooksLikeId(id, SlotIdPrefix))
                {
                    issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.InvalidId,
                        $"Идентификатор слота «{id}» не соответствует формату «С-<номер>»."));
                }

                if (seenIds.TryGetValue(id, out var firstRow))
                {
                    issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.DuplicateSlotId,
                        $"Слот «{id}» уже встречается в листе (строка {firstRow})."));
                }
                else
                {
                    seenIds[id] = rowNumber;
                }
            }

            var zone = ReadRequiredText(ws.Cell(rowNumber, zoneCol), "Зона", 50, ws.Name, rowNumber, id, issues);

            var dateCell = ws.Cell(rowNumber, dateCol);
            var dateOk = false;
            DateOnly date = default;
            if (dateCell.IsEmpty())
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «Дата»."));
            }
            else if (!(dateOk = ExcelCellReader.TryReadDate(dateCell, out date)))
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.SlotDateInvalid,
                    $"Некорректная дата слота «{ExcelCellReader.ReadText(dateCell)}». Ожидается формат ГГГГ-ММ-ДД или ДД.ММ.ГГГГ."));
            }

            var startCell = ws.Cell(rowNumber, startCol);
            var startOk = false;
            TimeOnly start = default;
            if (startCell.IsEmpty())
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «Начало»."));
            }
            else if (!(startOk = ExcelCellReader.TryReadTime(startCell, out start)))
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.SlotTimeInvalid,
                    $"Некорректное время начала слота «{ExcelCellReader.ReadText(startCell)}». Ожидается формат ЧЧ:ММ."));
            }

            var endCell = ws.Cell(rowNumber, endCol);
            var endOk = false;
            TimeOnly end = default;
            if (endCell.IsEmpty())
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «Конец»."));
            }
            else if (!(endOk = ExcelCellReader.TryReadTime(endCell, out end)))
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.SlotTimeInvalid,
                    $"Некорректное время окончания слота «{ExcelCellReader.ReadText(endCell)}». Ожидается формат ЧЧ:ММ."));
            }

            if (dateOk && startOk && endOk && end <= start)
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.SlotTimeRangeInvalid,
                    $"Время окончания слота ({Hm(end)}) должно быть позже времени начала ({Hm(start)})."));
            }

            var capacityOk = ExcelCellReader.TryReadInt(ws.Cell(rowNumber, capacityCol), out var capacity) && capacity > 0;
            if (!capacityOk)
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.SlotCapacityInvalid,
                    "Вместимость слота должна быть целым числом больше 0."));
            }

            if (issues.Count > 0)
            {
                outcome.Issues.AddRange(issues);
                continue;
            }

            outcome.Items.Add(new Slot
            {
                Id = id,
                Date = date,
                StartTime = start,
                EndTime = end,
                Zone = zone,
                Capacity = capacity,
            });
        }

        return outcome;
    }
}
