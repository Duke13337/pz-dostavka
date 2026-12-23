namespace Delivery.Core.Entities;

/// <summary>Заказ интернет-магазина (лист «Заказы»).</summary>
public class Order
{
    /// <summary>Идентификатор заказа, например «З-1001».</summary>
    public string Id { get; set; } = string.Empty;

    public string ClientName { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Zone { get; set; } = string.Empty;

    public string SlotId { get; set; } = string.Empty;

    public Slot? Slot { get; set; }

    /// <summary>Назначенный курьер; null — курьер ещё не назначен.</summary>
    public string? CourierId { get; set; }

    public Courier? Courier { get; set; }

    public decimal WeightKg { get; set; }

    public decimal Amount { get; set; }

    public OrderStatus Status { get; set; }
}
