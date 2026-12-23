using Delivery.Core.Entities;

namespace Delivery.Web.Security;

/// <summary>
/// Ограничивает действие или контроллер указанными ролями IP-доступа.
/// Проверяется отдельным слоем <see cref="IpAccessFilter"/> после определения роли по IP.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class RequireIpRoleAttribute : Attribute
{
    public RequireIpRoleAttribute(params IpRole[] roles)
    {
        if (roles.Length == 0)
        {
            throw new ArgumentException("Нужно указать хотя бы одну роль.", nameof(roles));
        }

        Roles = roles;
    }

    public IReadOnlyList<IpRole> Roles { get; }
}

/// <summary>Разрешает действие без проверки IP (служебные страницы вроде страницы ошибки).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class AllowAnonymousIpAttribute : Attribute
{
}
