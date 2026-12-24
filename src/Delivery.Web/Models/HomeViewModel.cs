using Delivery.Core.Entities;

namespace Delivery.Web.Models;

/// <summary>Данные главной страницы: сводка по загруженным данным и последнему импорту.</summary>
public sealed class HomeViewModel
{
    public int SlotsCount { get; init; }

    public int CouriersCount { get; init; }

    public int OrdersCount { get; init; }

    public int UnassignedCount { get; init; }

    public int IpEntriesCount { get; init; }

    public ImportRun? LastImport { get; init; }
}
