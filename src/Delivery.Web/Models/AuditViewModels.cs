using System.Globalization;
using Delivery.Core.Entities;

namespace Delivery.Web.Models;

/// <summary>Строка аудит-журнала с готовыми подписями для представления.</summary>
public sealed class AuditLogRowViewModel
{
    public required AuditLog Entry { get; init; }

    public string TimestampLocal => Entry.Timestamp.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    public string RoleTitle => Entry.Role ?? "—";

    public string ResultTitle => Entry.Result switch
    {
        AuditResult.Success => "Успешно",
        AuditResult.Denied => "Отказ",
        AuditResult.Failed => "Ошибка",
        _ => Entry.Result.ToString(),
    };

    public string ResultBadgeClass => Entry.Result switch
    {
        AuditResult.Success => "text-bg-success",
        AuditResult.Denied => "text-bg-danger",
        AuditResult.Failed => "text-bg-warning text-dark",
        _ => "text-bg-secondary",
    };

    public string DetailsTitle => string.IsNullOrWhiteSpace(Entry.Details) ? "—" : Entry.Details;

    public bool HasDetails => !string.IsNullOrWhiteSpace(Entry.Details);
}

/// <summary>Данные страницы аудит-журнала с активными фильтрами и постраничным выводом.</summary>
public sealed class AuditIndexViewModel
{
    public const int PageSize = 50;

    public static readonly IReadOnlyList<string> RoleOptions =
    [
        "Администратор",
        "Клиент",
        "Запрещён",
        "Срок действия истёк",
        "Нет доступа",
    ];

    public static readonly IReadOnlyList<(string Value, string Title)> ResultOptions =
    [
        ("", "Все результаты"),
        (nameof(AuditResult.Success), "Успешно"),
        (nameof(AuditResult.Denied), "Отказ"),
        (nameof(AuditResult.Failed), "Ошибка"),
    ];

    public static readonly IReadOnlyList<(string Value, string Title)> PeriodOptions =
    [
        ("", "За всё время"),
        ("1h", "За последний час"),
        ("24h", "За 24 часа"),
        ("7d", "За 7 дней"),
    ];

    public string? Ip { get; init; }

    public string? Result { get; init; }

    public string? Role { get; init; }

    public string? Period { get; init; }

    public string? Search { get; init; }

    public int Page { get; init; } = 1;

    public int TotalCount { get; init; }

    public int DeniedCount { get; init; }

    public int FailedCount { get; init; }

    public int UniqueIpCount { get; init; }

    public required IReadOnlyList<AuditLogRowViewModel> Entries { get; init; }

    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPreviousPage => Page > 1;

    public bool HasNextPage => Page < TotalPages;

    public bool HasFilters =>
        !string.IsNullOrWhiteSpace(Ip) ||
        !string.IsNullOrWhiteSpace(Result) ||
        !string.IsNullOrWhiteSpace(Role) ||
        !string.IsNullOrWhiteSpace(Period) ||
        !string.IsNullOrWhiteSpace(Search);

    /// <summary>Маршрут для ссылки на соседнюю страницу с сохранением фильтров.</summary>
    public Dictionary<string, string> RouteFor(int page)
    {
        var route = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(Ip)) route["ip"] = Ip;
        if (!string.IsNullOrWhiteSpace(Result)) route["result"] = Result;
        if (!string.IsNullOrWhiteSpace(Role)) route["role"] = Role;
        if (!string.IsNullOrWhiteSpace(Period)) route["period"] = Period;
        if (!string.IsNullOrWhiteSpace(Search)) route["search"] = Search;
        route["page"] = page.ToString(CultureInfo.InvariantCulture);
        return route;
    }
}
