using Delivery.Core.Entities;

namespace Delivery.Web.Security;

/// <summary>Отображаемые названия и цвета ролей доступа.</summary>
public static class RoleDisplay
{
    public static string Title(IpRole? role) => role switch
    {
        IpRole.Admin => "Администратор",
        IpRole.Client => "Клиент",
        IpRole.Denied => "Запрещён",
        _ => "Нет доступа",
    };

    public static string BadgeClass(IpRole? role) => role switch
    {
        IpRole.Admin => "text-bg-dark",
        IpRole.Client => "text-bg-primary",
        IpRole.Denied => "text-bg-danger",
        _ => "text-bg-secondary",
    };
}
