namespace Delivery.Core.Entities;

/// <summary>Запись белого списка IP-адресов (лист «IP-доступ» и ручное управление).</summary>
public class IpAccessEntry
{
    public int Id { get; set; }

    public string IpAddress { get; set; } = string.Empty;

    public IpRole Role { get; set; }

    /// <summary>Покупатель из Excel, которого администратор привязал к телефону.</summary>
    public string? ClientName { get; set; }

    public string? Device { get; set; }

    public string? Comment { get; set; }

    /// <summary>TTL привязки в часах; null — бессрочно.</summary>
    public int? TtlHours { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Момент истечения привязки; null — бессрочно.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? LastSeenAt { get; set; }
}
