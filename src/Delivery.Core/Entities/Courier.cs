namespace Delivery.Core.Entities;

/// <summary>Курьер (лист «Курьеры»).</summary>
public class Courier
{
    /// <summary>Идентификатор курьера, например «К-1».</summary>
    public string Id { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string Transport { get; set; } = string.Empty;

    public string Zone { get; set; } = string.Empty;

    /// <summary>Вместимость курьера в заказах.</summary>
    public int Capacity { get; set; }

    public List<Order> Orders { get; set; } = [];
}
