using Delivery.Core.Entities;
using Delivery.Core.Security;
using Delivery.Web.Security;

namespace Delivery.Web.Models;

/// <summary>Строка списка доступа: привязка IP, её текущее состояние и признаки для администратора.</summary>
public sealed class AccessEntryRowViewModel
{
    public required IpAccessEntry Entry { get; init; }

    public required AccessDecision Decision { get; init; }

    public required bool IsCurrent { get; init; }

    public string RoleTitle => RoleDisplay.Title(Entry.Role);

    public string RoleBadgeClass => RoleDisplay.BadgeClass(Entry.Role);

    public bool IsExpired =>
        Entry.Role != IpRole.Denied &&
        Entry.ExpiresAt is not null &&
        Decision.DenialReason == AccessDenialReason.Expired;

    public string StatusTitle => Entry.Role == IpRole.Denied
        ? "Запрещён"
        : IsExpired ? "Срок истёк" : "Активна";

    public string StatusBadgeClass => Entry.Role == IpRole.Denied
        ? "text-bg-danger"
        : IsExpired ? "text-bg-secondary" : "text-bg-success";

    public string TtlTitle => Entry.TtlHours is null ? "бессрочно" : $"{Entry.TtlHours} ч";
}

/// <summary>Данные страницы управления доступом по IP.</summary>
public sealed class AccessIndexViewModel
{
    public required IReadOnlyList<AccessEntryRowViewModel> Entries { get; init; }

    public required IReadOnlyList<string> Clients { get; init; }

    public required string CurrentIp { get; init; }

    public int ActiveCount => Entries.Count(e => e.Decision.IsAllowed);

    public int ExpiredCount => Entries.Count(e => e.IsExpired);

    public int DeniedCount => Entries.Count(e => e.Entry.Role == IpRole.Denied);
}
