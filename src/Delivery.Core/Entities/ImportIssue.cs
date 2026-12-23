namespace Delivery.Core.Entities;

/// <summary>Строка отчёта импорта: ошибка строки или конфликт между строками.</summary>
public class ImportIssue
{
    public int Id { get; set; }

    public int ImportRunId { get; set; }

    public ImportRun ImportRun { get; set; } = null!;

    /// <summary>Лист исходного файла, например «Заказы».</summary>
    public string Sheet { get; set; } = string.Empty;

    /// <summary>Номер строки в Excel (как видит пользователь).</summary>
    public int RowNumber { get; set; }

    /// <summary>Идентификатор сущности строки, например «З-1032».</summary>
    public string? EntityId { get; set; }

    public ImportIssueSeverity Severity { get; set; }

    /// <summary>Машиночитаемый код причины: slot_not_found, courier_overlap и т. д.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Понятное человеку объяснение на русском.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Связанная сущность (например, второй заказ из конфликта).</summary>
    public string? RelatedEntityId { get; set; }
}
