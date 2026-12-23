namespace Delivery.Core.Entities;

/// <summary>Один запуск импорта Excel-файла.</summary>
public class ImportRun
{
    public int Id { get; set; }

    public string FileName { get; set; } = string.Empty;

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public string? ImportedByIp { get; set; }

    /// <summary>Всего строк данных в обработанных листах.</summary>
    public int TotalRows { get; set; }

    /// <summary>Строк принято в базу.</summary>
    public int AcceptedRows { get; set; }

    /// <summary>Строк с ошибками (ImportIssueSeverity.Error).</summary>
    public int ErrorCount { get; set; }

    /// <summary>Строк с конфликтами (ImportIssueSeverity.Conflict).</summary>
    public int ConflictCount { get; set; }

    /// <summary>Итоги по листам в формате JSON (для страницы статистики импорта).</summary>
    public string? SheetStatsJson { get; set; }

    public List<ImportIssue> Issues { get; set; } = [];
}
