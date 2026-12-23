using System.Globalization;
using Delivery.Core.Entities;

namespace Delivery.Core.Services;

/// <summary>Единый формат дат, времени и окон доставки для отчётов и сообщений о конфликтах.</summary>
public static class ScheduleFormat
{
    public static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Date(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public static string Window(Slot slot) => $"{Date(slot.Date)}, {Time(slot.StartTime)}–{Time(slot.EndTime)}";

    /// <summary>Окна пересекаются в один день; интервал полуоткрытый [начало, конец), стык 12:00 не пересечение.</summary>
    public static bool Overlaps(Slot first, Slot second) =>
        first.Date == second.Date && first.StartTime < second.EndTime && second.StartTime < first.EndTime;

    public static string OverlapText(Slot first, Slot second)
    {
        var start = first.StartTime > second.StartTime ? first.StartTime : second.StartTime;
        var end = first.EndTime < second.EndTime ? first.EndTime : second.EndTime;
        return $"{Date(first.Date)}, {Time(start)}–{Time(end)}";
    }
}
