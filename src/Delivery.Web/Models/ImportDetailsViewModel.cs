using Delivery.Core.Entities;
using Delivery.Core.Import;

namespace Delivery.Web.Models;

/// <summary>Сводка по одному виду замечаний (код + важность) для страницы отчёта.</summary>
public sealed record ImportIssueTypeSummary(
    ImportIssueSeverity Severity,
    string Code,
    string Title,
    int CaseCount,
    int RowCount,
    IReadOnlyList<string> Entities);

/// <summary>Отчёт по одному запуску импорта: сводка, статистика по листам и список замечаний.</summary>
public sealed class ImportDetailsViewModel
{
    public required ImportRun Run { get; init; }

    public required IReadOnlyList<ImportSheetStats> SheetStats { get; init; }

    public required IReadOnlyList<ImportIssue> Issues { get; init; }

    /// <summary>Строк с замечаниями (уникальные лист + строка).</summary>
    public int IssueRowCount => Issues
        .Select(i => (i.Sheet, i.RowNumber))
        .Distinct()
        .Count();

    /// <summary>Строк с ошибками.</summary>
    public int ErrorRowCount => RowCount(ImportIssueSeverity.Error);

    /// <summary>Строк с конфликтами.</summary>
    public int ConflictRowCount => RowCount(ImportIssueSeverity.Conflict);

    /// <summary>
    /// Число конфликтов как случаев: пересечение окон даёт одну пару строк (обе строки в отчёте —
    /// один конфликт), остальные конфликты считаются по строкам.
    /// </summary>
    public int ConflictCaseCount => Issues
        .Where(i => i.Severity == ImportIssueSeverity.Conflict)
        .Select(ConflictCaseKey)
        .Distinct(StringComparer.Ordinal)
        .Count();

    /// <summary>Ошибок слота: строка листа «Слоты» или заказ, ссылающийся на несуществующий слот.</summary>
    public int SlotErrorRowCount => Issues
        .Where(i => i.Severity == ImportIssueSeverity.Error && IsSlotError(i))
        .Select(i => (i.Sheet, i.RowNumber))
        .Distinct()
        .Count();

    /// <summary>Замечания, сгруппированные по коду: сколько случаев/строк и какие объекты затронуты.</summary>
    public IReadOnlyList<ImportIssueTypeSummary> Types => Issues
        .GroupBy(i => (i.Severity, i.Code))
        .Select(g => new ImportIssueTypeSummary(
            g.Key.Severity,
            g.Key.Code,
            ImportIssueCodes.Describe(g.Key.Code),
            g.Select(CaseKeyForIssue).Distinct(StringComparer.Ordinal).Count(),
            g.Select(i => (i.Sheet, i.RowNumber)).Distinct().Count(),
            g.Select(i => i.EntityId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct()
                .Select(id => id!)
                .ToList()))
        .OrderBy(t => t.Severity == ImportIssueSeverity.Conflict ? 0 : 1)
        .ThenByDescending(t => t.CaseCount)
        .ThenBy(t => t.Code, StringComparer.Ordinal)
        .ToList();

    private int RowCount(ImportIssueSeverity severity) => Issues
        .Where(i => i.Severity == severity)
        .Select(i => (i.Sheet, i.RowNumber))
        .Distinct()
        .Count();

    private static bool IsSlotError(ImportIssue issue) =>
        issue.Code == ImportIssueCodes.SlotNotFound || issue.Sheet == ExcelImportParser.SlotsSheet;

    private static string CaseKeyForIssue(ImportIssue issue) =>
        issue.Severity == ImportIssueSeverity.Conflict
            ? ConflictCaseKey(issue)
            : $"row:{issue.Sheet}:{issue.RowNumber}:{issue.Code}";

    private static string ConflictCaseKey(ImportIssue issue)
    {
        if (issue.Code == ImportIssueCodes.CourierOverlap && !string.IsNullOrWhiteSpace(issue.RelatedEntityId))
        {
            var entityId = issue.EntityId ?? string.Empty;
            var relatedId = issue.RelatedEntityId!;
            var first = string.CompareOrdinal(entityId, relatedId) <= 0 ? entityId : relatedId;
            var second = string.CompareOrdinal(entityId, relatedId) <= 0 ? relatedId : entityId;
            return $"overlap:{issue.Sheet}:{first}:{second}";
        }

        return $"row:{issue.Sheet}:{issue.RowNumber}:{issue.Code}";
    }
}
