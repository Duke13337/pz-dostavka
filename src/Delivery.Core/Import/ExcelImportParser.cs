using System.Globalization;
using ClosedXML.Excel;
using Delivery.Core.Entities;
using Delivery.Core.Services;

namespace Delivery.Core.Import;

/// <summary>
/// Разбор и валидация Excel-файла варианта «Доставка»: листы «Заказы», «Курьеры», «Слоты», «IP-доступ».
/// Парсер не обращается к БД и возвращает разобранные сущности вместе с отчётом об ошибках и конфликтах.
/// </summary>
public sealed partial class ExcelImportParser
{
    public const string OrdersSheet = "Заказы";
    public const string CouriersSheet = "Курьеры";
    public const string SlotsSheet = "Слоты";
    public const string IpSheet = "IP-доступ";
    public const string RulesSheet = "Валидация импорта";

    private const string SlotIdPrefix = "С-";
    private const string CourierIdPrefix = "К-";
    private const string OrderIdPrefix = "З-";

    private readonly ConflictService _conflicts;

    public ExcelImportParser(ConflictService? conflictService = null)
    {
        _conflicts = conflictService ?? new ConflictService();
    }

    /// <summary>Разбирает книгу Excel: корректные строки попадают в результат, проблемные — в отчёт.</summary>
    public ImportParseResult Parse(Stream stream, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(stream);

        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception ex)
        {
            throw new ImportFormatException("Не удалось открыть файл как книгу Excel (.xlsx).", ex);
        }

        using (workbook)
        {
            var slotsOutcome = ParseSlots(RequireSheet(workbook, SlotsSheet));
            var couriersOutcome = ParseCouriers(RequireSheet(workbook, CouriersSheet));
            var ordersOutcome = ParseOrders(RequireSheet(workbook, OrdersSheet), slotsOutcome.Items, couriersOutcome.Items);

            // Лист «IP-доступ» необязателен: вариант требует импортировать три листа (заказы, курьеры, слоты),
            // а список доступа может вестись администратором вручную или приходить вместе с демо-файлом.
            var ipSheet = FindOptionalSheet(workbook, IpSheet);
            var ipOutcome = ipSheet is null ? new SheetOutcome<IpAccessEntry>() : ParseIpEntries(ipSheet, now);

            var sheetStats = new List<ImportSheetStats>
            {
                BuildStats(OrdersSheet, ordersOutcome),
                BuildStats(CouriersSheet, couriersOutcome),
                BuildStats(SlotsSheet, slotsOutcome),
            };
            if (ipSheet is not null)
            {
                sheetStats.Add(BuildStats(IpSheet, ipOutcome));
            }

            var issues = new List<ImportIssue>();
            issues.AddRange(ordersOutcome.Issues);
            issues.AddRange(couriersOutcome.Issues);
            issues.AddRange(slotsOutcome.Issues);
            issues.AddRange(ipOutcome.Issues);
            issues = issues
                .OrderBy(i => SheetRank(i.Sheet))
                .ThenBy(i => i.RowNumber)
                .ToList();

            return new ImportParseResult
            {
                Slots = slotsOutcome.Items,
                Couriers = couriersOutcome.Items,
                Orders = ordersOutcome.Items,
                IpAccessEntries = ipOutcome.Items,
                Issues = issues,
                SheetStats = sheetStats,
                TotalRows = sheetStats.Sum(s => s.TotalRows),
                AcceptedRows = sheetStats.Sum(s => s.AcceptedRows),
                ErrorCount = sheetStats.Sum(s => s.ErrorRows),
                ConflictCount = sheetStats.Sum(s => s.ConflictRows),
            };
        }
    }

    private sealed class SheetOutcome<T>
    {
        public List<T> Items { get; } = [];

        public List<ImportIssue> Issues { get; } = [];

        public int TotalRows { get; set; }
    }

    private sealed class TableLayout
    {
        public required int HeaderRow { get; init; }

        public required Dictionary<string, int> Columns { get; init; }
    }

    private static IXLWorksheet RequireSheet(XLWorkbook workbook, string name)
    {
        var worksheet = FindOptionalSheet(workbook, name);
        return worksheet ?? throw new ImportFormatException($"В файле не найден обязательный лист «{name}».");
    }

    private static IXLWorksheet? FindOptionalSheet(XLWorkbook workbook, string name) =>
        workbook.Worksheets.FirstOrDefault(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Находит строку заголовков по якорному столбцу и собирает карту «заголовок → номер столбца».</summary>
    private static TableLayout LocateTable(IXLWorksheet ws, string anchorHeader)
    {
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
        var lastColumn = ws.LastColumnUsed()?.ColumnNumber() ?? 0;

        for (var row = 1; row <= Math.Min(lastRow, 30); row++)
        {
            for (var column = 1; column <= lastColumn; column++)
            {
                var text = ExcelCellReader.ReadText(ws.Cell(row, column));
                if (!string.Equals(text, anchorHeader, StringComparison.OrdinalIgnoreCase)) continue;

                var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (var c = 1; c <= lastColumn; c++)
                {
                    var header = Normalize(ExcelCellReader.ReadText(ws.Cell(row, c)));
                    if (header.Length > 0) columns.TryAdd(header, c);
                }

                return new TableLayout { HeaderRow = row, Columns = columns };
            }
        }

        throw new ImportFormatException($"На листе «{ws.Name}» не найдена строка заголовков (ожидается столбец «{anchorHeader}»).");
    }

    private static int FindColumn(TableLayout layout, string sheet, params string[] names)
    {
        foreach (var name in names)
        {
            if (layout.Columns.TryGetValue(Normalize(name), out var exact)) return exact;
        }

        foreach (var name in names)
        {
            var prefix = Normalize(name);
            foreach (var (header, column) in layout.Columns)
            {
                if (header.StartsWith(prefix, StringComparison.Ordinal)) return column;
            }
        }

        throw new ImportFormatException($"На листе «{sheet}» не найден обязательный столбец «{names[0]}».");
    }

    private static string Normalize(string text) => text.Trim().ToLowerInvariant().Replace('ё', 'е');

    private static bool IsDataRow(IXLWorksheet ws, int rowNumber, int[] mappedColumns, string keyText, string? idPrefix)
    {
        var nonEmpty = 0;
        foreach (var column in mappedColumns)
        {
            if (!ws.Cell(rowNumber, column).IsEmpty()) nonEmpty++;
        }

        if (nonEmpty >= 2) return true;
        return idPrefix is not null && LooksLikeId(keyText, idPrefix);
    }

    private static bool LooksLikeId(string text, string prefix)
    {
        if (text.Length <= prefix.Length) return false;
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;

        for (var i = prefix.Length; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i])) return false;
        }

        return true;
    }

    private static ImportIssue Issue(
        string sheet,
        int rowNumber,
        string? entityId,
        ImportIssueSeverity severity,
        string code,
        string message,
        string? relatedEntityId = null) => new()
    {
        Sheet = sheet,
        RowNumber = rowNumber,
        EntityId = NullIfEmpty(entityId),
        Severity = severity,
        Code = code,
        Message = message,
        RelatedEntityId = NullIfEmpty(relatedEntityId),
    };

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string ReadRequiredText(
        IXLCell cell,
        string fieldName,
        int maxLength,
        string sheet,
        int rowNumber,
        string? entityId,
        List<ImportIssue> issues)
    {
        var text = ExcelCellReader.ReadText(cell);
        if (text.Length == 0)
        {
            issues.Add(Issue(sheet, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                $"Не заполнено обязательное поле «{fieldName}»."));
        }
        else if (text.Length > maxLength)
        {
            issues.Add(Issue(sheet, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.FieldTooLong,
                $"Поле «{fieldName}» длиннее {maxLength} символов."));
        }

        return text;
    }

    private static ImportSheetStats BuildStats<T>(string sheet, SheetOutcome<T> outcome)
    {
        var errorRows = outcome.Issues
            .Where(i => i.Severity == ImportIssueSeverity.Error)
            .Select(i => i.RowNumber)
            .Distinct()
            .Count();
        var conflictRows = outcome.Issues
            .Where(i => i.Severity == ImportIssueSeverity.Conflict)
            .Select(i => i.RowNumber)
            .Distinct()
            .Count();

        return new ImportSheetStats(sheet, outcome.TotalRows, outcome.Items.Count, errorRows, conflictRows);
    }

    private static int SheetRank(string sheet) => sheet switch
    {
        OrdersSheet => 0,
        CouriersSheet => 1,
        SlotsSheet => 2,
        IpSheet => 3,
        _ => 4,
    };

    private static string Hm(TimeOnly time) => ScheduleFormat.Time(time);

    private static string DmY(DateOnly date) => ScheduleFormat.Date(date);

    private static string FormatWindow(Slot slot) => ScheduleFormat.Window(slot);
}
