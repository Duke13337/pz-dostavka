using Delivery.Core.Entities;
using Delivery.Core.Import;

namespace Delivery.Web.Models;

/// <summary>Отчёт по одному запуску импорта: сводка, статистика по листам и список замечаний.</summary>
public sealed class ImportDetailsViewModel
{
    public required ImportRun Run { get; init; }

    public required IReadOnlyList<ImportSheetStats> SheetStats { get; init; }

    public required IReadOnlyList<ImportIssue> Issues { get; init; }
}
