namespace Delivery.Core.Entities;

/// <summary>Запись аудит-журнала: кто, что и с каким результатом запросил.</summary>
public class AuditLog
{
    public long Id { get; set; }

    public DateTimeOffset Timestamp { get; set; }

    public string IpAddress { get; set; } = string.Empty;

    /// <summary>Роль на момент запроса: Администратор, Клиент, Запрещён или null.</summary>
    public string? Role { get; set; }

    public string Method { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    /// <summary>Человекочитаемое действие, например «Просмотр заказов».</summary>
    public string Action { get; set; } = string.Empty;

    public AuditResult Result { get; set; }

    public int StatusCode { get; set; }

    public string? Details { get; set; }
}
