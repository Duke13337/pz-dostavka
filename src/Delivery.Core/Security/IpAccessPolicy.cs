using System.Globalization;
using Delivery.Core.Entities;

namespace Delivery.Core.Security;

/// <summary>Причина отказа в доступе по IP-адресу.</summary>
public enum AccessDenialReason
{
    None,
    UnknownIp,
    DeniedByList,
    Expired,
}

/// <summary>Итог проверки IP-адреса: роль, доступ и причина отказа.</summary>
public sealed record AccessDecision(
    IpRole? Role,
    bool IsAllowed,
    AccessDenialReason DenialReason,
    string? DenialMessage)
{
    public bool IsAdmin => IsAllowed && Role == IpRole.Admin;

    public bool IsClient => IsAllowed && Role == IpRole.Client;
}

/// <summary>Чистая логика IP-фильтра: белый список, роли, запрет и TTL привязки.</summary>
public static class IpAccessPolicy
{
    public static AccessDecision Evaluate(IpAccessEntry? entry, DateTimeOffset now, bool isLocalhost = false)
    {
        if (entry is null)
        {
            // localhost (ВМ) — рабочее место администратора по требованиям, даже если список ещё не импортирован.
            return isLocalhost
                ? new AccessDecision(IpRole.Admin, true, AccessDenialReason.None, null)
                : new AccessDecision(null, false, AccessDenialReason.UnknownIp, "IP-адрес отсутствует в списке доступа.");
        }

        if (entry.Role == IpRole.Denied)
        {
            return new AccessDecision(
                IpRole.Denied,
                false,
                AccessDenialReason.DeniedByList,
                "Доступ для этого IP-адреса запрещён в списке доступа.");
        }

        if (entry.ExpiresAt is not null && entry.ExpiresAt <= now)
        {
            var until = entry.ExpiresAt.Value.ToUniversalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            return new AccessDecision(
                entry.Role,
                false,
                AccessDenialReason.Expired,
                $"Срок действия привязки IP истёк ({until} UTC). Добавьте IP заново или продлите TTL.");
        }

        return new AccessDecision(entry.Role, true, AccessDenialReason.None, null);
    }
}
