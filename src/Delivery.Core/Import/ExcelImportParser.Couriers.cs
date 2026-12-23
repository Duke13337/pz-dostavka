using ClosedXML.Excel;
using Delivery.Core.Entities;

namespace Delivery.Core.Import;

public sealed partial class ExcelImportParser
{
    private static SheetOutcome<Courier> ParseCouriers(IXLWorksheet ws)
    {
        var outcome = new SheetOutcome<Courier>();
        var layout = LocateTable(ws, "ID");
        var idCol = FindColumn(layout, ws.Name, "ID");
        var nameCol = FindColumn(layout, ws.Name, "ФИО");
        var phoneCol = FindColumn(layout, ws.Name, "Телефон");
        var transportCol = FindColumn(layout, ws.Name, "Транспорт");
        var zoneCol = FindColumn(layout, ws.Name, "Зона");
        var capacityCol = FindColumn(layout, ws.Name, "Вместимость");
        int[] mapped = [idCol, nameCol, phoneCol, transportCol, zoneCol, capacityCol];

        var lastRow = ws.LastRowUsed()?.RowNumber() ?? layout.HeaderRow;
        var seenIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var rowNumber = layout.HeaderRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var id = ExcelCellReader.ReadText(ws.Cell(rowNumber, idCol));
            if (!IsDataRow(ws, rowNumber, mapped, id, CourierIdPrefix)) continue;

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
                        "Идентификатор курьера длиннее 20 символов."));
                }

                if (!LooksLikeId(id, CourierIdPrefix))
                {
                    issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.InvalidId,
                        $"Идентификатор курьера «{id}» не соответствует формату «К-<номер>»."));
                }

                if (seenIds.TryGetValue(id, out var firstRow))
                {
                    issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.DuplicateCourierId,
                        $"Курьер «{id}» уже встречается в листе (строка {firstRow})."));
                }
                else
                {
                    seenIds[id] = rowNumber;
                }
            }

            var fullName = ReadRequiredText(ws.Cell(rowNumber, nameCol), "ФИО", 200, ws.Name, rowNumber, id, issues);
            var phone = ReadRequiredText(ws.Cell(rowNumber, phoneCol), "Телефон", 30, ws.Name, rowNumber, id, issues);
            var transport = ReadRequiredText(ws.Cell(rowNumber, transportCol), "Транспорт", 20, ws.Name, rowNumber, id, issues);
            var zone = ReadRequiredText(ws.Cell(rowNumber, zoneCol), "Зона", 50, ws.Name, rowNumber, id, issues);

            var capacityOk = ExcelCellReader.TryReadInt(ws.Cell(rowNumber, capacityCol), out var capacity) && capacity > 0;
            if (!capacityOk)
            {
                issues.Add(Issue(ws.Name, rowNumber, id, ImportIssueSeverity.Error, ImportIssueCodes.CourierCapacityInvalid,
                    "Вместимость курьера должна быть целым числом больше 0."));
            }

            if (issues.Count > 0)
            {
                outcome.Issues.AddRange(issues);
                continue;
            }

            outcome.Items.Add(new Courier
            {
                Id = id,
                FullName = fullName,
                Phone = phone,
                Transport = transport,
                Zone = zone,
                Capacity = capacity,
            });
        }

        return outcome;
    }
}
