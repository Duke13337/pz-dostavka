using Delivery.Core.Security;

namespace Delivery.Web.Models;

/// <summary>Данные страницы 403: кто запросил доступ и почему получил отказ.</summary>
public sealed class AccessDeniedViewModel
{
    public required string Heading { get; init; }

    public required string Message { get; init; }

    public required string IpAddress { get; init; }

    public required string RoleTitle { get; init; }

    public string? RequiredRoles { get; init; }

    public AccessDenialReason DenialReason { get; init; }

    public bool IsUnknownIp => DenialReason == AccessDenialReason.UnknownIp;
}
