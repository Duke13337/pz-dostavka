using Delivery.Core.Entities;

namespace Delivery.Web.Models;

/// <summary>Загрузка одного курьера: активные и все назначенные заказы относительно вместимости.</summary>
public sealed record CourierLoadViewModel(Courier Courier, int ActiveOrders, int TotalOrders)
{
    public int Capacity => Courier.Capacity;

    public int LoadPercent => Capacity <= 0
        ? 0
        : (int)Math.Min(100, Math.Round(ActiveOrders * 100.0 / Capacity, MidpointRounding.AwayFromZero));

    public bool IsOverloaded => ActiveOrders > Capacity;
}

/// <summary>Данные диспетчерской: справочники, заказы и загрузка курьеров.</summary>
public sealed class DispatchViewModel
{
    public required IReadOnlyList<Slot> Slots { get; init; }

    public required IReadOnlyList<Courier> Couriers { get; init; }

    public required IReadOnlyList<Order> Orders { get; init; }

    public required IReadOnlyDictionary<string, Slot> SlotById { get; init; }

    public required IReadOnlyDictionary<string, Courier> CourierById { get; init; }

    public required IReadOnlyList<CourierLoadViewModel> CourierLoads { get; init; }

    public static string OrderStatusTitle(OrderStatus status) => status switch
    {
        OrderStatus.New => "Новый",
        OrderStatus.Assembled => "Собран",
        OrderStatus.InTransit => "В пути",
        OrderStatus.Delivered => "Доставлен",
        _ => status.ToString(),
    };

    public static string OrderStatusBadgeClass(OrderStatus status) => status switch
    {
        OrderStatus.New => "text-bg-secondary",
        OrderStatus.Assembled => "text-bg-info",
        OrderStatus.InTransit => "text-bg-primary",
        OrderStatus.Delivered => "text-bg-success",
        _ => "text-bg-light",
    };
}
