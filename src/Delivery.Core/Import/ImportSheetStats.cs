using System.Text.Json;

namespace Delivery.Core.Import;

/// <summary>Итоги импорта по одному листу Excel (для страницы статистики).</summary>
public sealed record ImportSheetStats(string Sheet, int TotalRows, int AcceptedRows, int ErrorRows, int ConflictRows);

/// <summary>Сериализация статистики по листам в JSON-колонку ImportRun.SheetStatsJson.</summary>
public static class ImportSheetStatsJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(IEnumerable<ImportSheetStats> stats) =>
        JsonSerializer.Serialize(stats, Options);

    public static List<ImportSheetStats> Deserialize(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<ImportSheetStats>>(json, Options) ?? [];
}
