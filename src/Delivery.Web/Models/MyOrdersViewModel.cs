using System.Globalization;
using Delivery.Core.Entities;
using Delivery.Core.Services;

namespace Delivery.Web.Models;

/// <summary>Заказ в клиентской зоне: состав, окно доставки, курьер и статусы.</summary>
public sealed record ClientOrderViewModel(Order Order, Slot? Slot, Courier? Courier)
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public string StatusTitle => Order.Status switch
    {
        OrderStatus.New => "Новый",
        OrderStatus.Assembled => "Собран",
        OrderStatus.InTransit => "В пути",
        OrderStatus.Delivered => "Доставлен",
        _ => Order.Status.ToString(),
    };

    public string StatusBadgeClass => Order.Status switch
    {
        OrderStatus.New => "text-bg-secondary",
        OrderStatus.Assembled => "text-bg-info",
        OrderStatus.InTransit => "text-bg-primary",
        OrderStatus.Delivered => "text-bg-success",
        _ => "text-bg-light",
    };

    public bool IsCourierAssigned => Courier is not null;

    public string CourierStatusTitle => IsCourierAssigned ? "Курьер назначен" : "Курьер ещё не назначен";

    public string CourierStatusBadgeClass => IsCourierAssigned ? "text-bg-success" : "text-bg-secondary";

    public string CourierTitle => Courier is null
        ? "Курьер не назначен"
        : $"{Courier.FullName} ({Courier.Id})";

    public string CourierDetails => Courier is null
        ? "Курьер появится после назначения диспетчером."
        : $"{Courier.Transport} · зона «{Courier.Zone}» · {Courier.Phone}";

    public string WindowTitle => Slot is null
        ? "Окно доставки не найдено"
        : $"{Slot.Id} · {ScheduleFormat.Window(Slot)}";

    public string WindowZone => Slot?.Zone ?? Order.Zone;

    public string WeightTitle => $"{Order.WeightKg.ToString("0.##", Russian)} кг";

    public string AmountTitle => $"{Order.Amount.ToString("N2", Russian)} ₽";
}

/// <summary>Данные клиентской страницы «Мои заказы».</summary>
public sealed class MyOrdersViewModel
{
    public required IReadOnlyList<string> Clients { get; init; }

    public string? SelectedClient { get; init; }

    public string? UnknownClient { get; init; }

    public required IReadOnlyList<ClientOrderViewModel> Orders { get; init; }

    public bool HasSelection => SelectedClient is not null;
}
