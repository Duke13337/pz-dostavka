using Delivery.Core.Entities;

namespace Delivery.Core.Import;

/// <summary>Результат разбора Excel-файла: данные для загрузки в БД и отчёт о замечаниях.</summary>
public sealed class ImportParseResult
{
    public IReadOnlyList<Slot> Slots { get; init; } = [];

    public IReadOnlyList<Courier> Couriers { get; init; } = [];

    public IReadOnlyList<Order> Orders { get; init; } = [];

    public IReadOnlyList<IpAccessEntry> IpAccessEntries { get; init; } = [];

    /// <summary>Ошибки и конфликты; строки с замечаниями в БД не попадают.</summary>
    public IReadOnlyList<ImportIssue> Issues { get; init; } = [];

    public IReadOnlyList<ImportSheetStats> SheetStats { get; init; } = [];

    public int TotalRows { get; init; }

    public int AcceptedRows { get; init; }

    public int ErrorCount { get; init; }

    public int ConflictCount { get; init; }
}
