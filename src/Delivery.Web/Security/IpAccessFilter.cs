using System.Reflection;
using Delivery.Core.Entities;
using Delivery.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Delivery.Web.Security;

/// <summary>
/// Отдельный слой авторизации: глобальный фильтр проверяет, что IP прошёл IP-фильтр,
/// и что роль клиента допускает действие. При отказе возвращает страницу 403 без выполнения действия.
/// </summary>
public sealed class IpAccessFilter : IAsyncAuthorizationFilter
{
    private const string AccessDeniedView = "~/Views/Shared/AccessDenied.cshtml";
    private readonly ClientContext _client;

    public IpAccessFilter(ClientContext client)
    {
        _client = client;
    }

    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var actionDescriptor = context.ActionDescriptor;

        if (FindAttribute<AllowAnonymousIpAttribute>(actionDescriptor) is not null)
        {
            return Task.CompletedTask;
        }

        if (!_client.IsAllowed)
        {
            context.Result = DeniedResult(
                context,
                heading: "Доступ запрещён",
                message: _client.Decision.DenialMessage ?? "Доступ с этого IP-адреса запрещён.",
                requiredRoles: null);
            return Task.CompletedTask;
        }

        var requirement = FindAttribute<RequireIpRoleAttribute>(actionDescriptor);
        if (requirement is not null && (_client.Role is null || !requirement.Roles.Contains(_client.Role.Value)))
        {
            var required = string.Join(", ", requirement.Roles.Select(r => RoleDisplay.Title(r)));
            context.Result = DeniedResult(
                context,
                heading: "Недостаточно прав",
                message: $"Ваш IP-адрес определён с ролью «{_client.RoleTitle}». Раздел доступен только ролям: {required}.",
                requiredRoles: required);
            return Task.CompletedTask;
        }

        return Task.CompletedTask;
    }

    private ViewResult DeniedResult(
        AuthorizationFilterContext context,
        string heading,
        string message,
        string? requiredRoles)
    {
        var model = new AccessDeniedViewModel
        {
            Heading = heading,
            Message = message,
            IpAddress = _client.IpAddress,
            RoleTitle = _client.RoleTitle,
            RequiredRoles = requiredRoles,
            DenialReason = _client.Decision.DenialReason,
        };

        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), context.ModelState)
        {
            Model = model,
        };
        viewData["Title"] = heading;

        return new ViewResult
        {
            ViewName = AccessDeniedView,
            StatusCode = StatusCodes.Status403Forbidden,
            ViewData = viewData,
        };
    }

    private static T? FindAttribute<T>(Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor descriptor)
        where T : Attribute
    {
        if (descriptor is ControllerActionDescriptor controllerAction)
        {
            return controllerAction.MethodInfo.GetCustomAttribute<T>(inherit: true)
                   ?? controllerAction.ControllerTypeInfo.GetCustomAttribute<T>(inherit: true);
        }

        return descriptor.EndpointMetadata.OfType<T>().FirstOrDefault();
    }
}
