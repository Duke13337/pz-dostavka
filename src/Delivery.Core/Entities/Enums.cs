namespace Delivery.Core.Entities;

/// <summary>Статус заказа (значения из листа «Заказы»).</summary>
public enum OrderStatus
{
    New,
    Assembled,
    InTransit,
    Delivered
}

/// <summary>Роль, выдаваемая IP-адресу из белого списка.</summary>
public enum IpRole
{
    Admin,
    Client,
    Denied
}

/// <summary>Класс проблемы, найденной при импорте Excel.</summary>
public enum ImportIssueSeverity
{
    Error,
    Conflict
}

/// <summary>Результат запроса для аудит-журнала.</summary>
public enum AuditResult
{
    Success,
    Denied,
    Failed
}
