using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Security;

/// <summary>
/// Слой IP-авторизации: определяет IP клиента, ищет привязку в белом списке и применяет
/// <see cref="IpAccessPolicy"/> (роль, запрет, TTL). Результат сохраняется в <see cref="ClientContext"/>.
/// </summary>
public sealed class IpAccessMiddleware
{
    private const string UnknownIp = "неизвестен";
    private static readonly TimeSpan LastSeenThrottle = TimeSpan.FromSeconds(15);

    private static readonly string[] StaticPrefixes =
    [
        "/css/",
        "/js/",
        "/lib/",
        "/_framework/",
        "/_vs/",
        "/favicon.ico",
        "/Delivery.Web.styles.css",
    ];

    private readonly RequestDelegate _next;

    public IpAccessMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        AppDbContext db,
        ClientContext client,
        TimeProvider timeProvider)
    {
        var normalizedIp = IpAddressHelper.Normalize(context.Connection.RemoteIpAddress);
        var isLocalhost = normalizedIp is not null && IpAddressHelper.IsLocalhost(normalizedIp);

        IpAccessEntry? entry = null;
        if (normalizedIp is not null)
        {
            entry = await db.IpAccessEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.IpAddress == normalizedIp, context.RequestAborted);
        }

        var now = timeProvider.GetUtcNow();
        var decision = IpAccessPolicy.Evaluate(entry, now, isLocalhost);
        client.Set(normalizedIp ?? UnknownIp, isLocalhost, entry, decision);

        // Отмечаем активность сессии для действующих привязок (не чаще раза в 15 секунд).
        if (decision.IsAllowed && entry is not null && !IsStaticAsset(context.Request.Path))
        {
            if (entry.LastSeenAt is null || now - entry.LastSeenAt.Value >= LastSeenThrottle)
            {
                await db.IpAccessEntries
                    .Where(e => e.Id == entry.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.LastSeenAt, now), context.RequestAborted);
            }
        }

        await _next(context);
    }

    private static bool IsStaticAsset(PathString path)
    {
        var value = path.Value;
        if (string.IsNullOrEmpty(value)) return false;

        return StaticPrefixes.Any(prefix => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
