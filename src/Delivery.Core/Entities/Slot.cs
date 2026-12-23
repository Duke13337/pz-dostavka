namespace Delivery.Core.Entities;

/// <summary>Слот доставки (лист «Слоты»).</summary>
public class Slot
{
    /// <summary>Идентификатор слота, например «С-201».</summary>
    public string Id { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public string Zone { get; set; } = string.Empty;

    /// <summary>Вместимость слота в заказах.</summary>
    public int Capacity { get; set; }

    public List<Order> Orders { get; set; } = [];
}
