using Delivery.Core.Entities;
using Delivery.Core.Security;

namespace Delivery.Web.Security;

/// <summary>
/// Результат IP-авторизации текущего запроса. Заполняется middleware отдельного слоя доступа
/// и используется фильтром ролей, представлениями и аудит-журналом.
/// </summary>
public sealed class ClientContext
{
    public string IpAddress { get; private set; } = "неизвестен";

    public bool IsLocalhost { get; private set; }

    public IpAccessEntry? Entry { get; private set; }

    public AccessDecision Decision { get; private set; } =
        new(null, false, AccessDenialReason.UnknownIp, "IP-адрес не определён.");

    public bool IsAllowed => Decision.IsAllowed;

    public bool IsAdmin => Decision.IsAdmin;

    public bool IsClient => Decision.IsClient;

    /// <summary>Роль только для успешно прошедшего проверку IP; иначе null.</summary>
    public IpRole? Role => Decision.IsAllowed ? Decision.Role : null;

    public string RoleTitle => Decision.IsAllowed
        ? RoleDisplay.Title(Decision.Role)
        : Decision.DenialReason switch
        {
            AccessDenialReason.DeniedByList => "Запрещён",
            AccessDenialReason.Expired => "Срок действия истёк",
            _ => "Нет доступа",
        };

    public string RoleBadgeClass => Decision.IsAllowed
        ? RoleDisplay.BadgeClass(Decision.Role)
        : "text-bg-danger";

    public void Set(string ipAddress, bool isLocalhost, IpAccessEntry? entry, AccessDecision decision)
    {
        IpAddress = ipAddress;
        IsLocalhost = isLocalhost;
        Entry = entry;
        Decision = decision;
    }
}
