using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Core.Services;
using Delivery.Web.Models;
using Delivery.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Controllers;

[RequireIpRole(IpRole.Admin)]
public class DispatchController : Controller
{
    private readonly AppDbContext _db;
    private readonly DispatchService _dispatchService;

    public DispatchController(AppDbContext db, DispatchService dispatchService)
    {
        _db = db;
        _dispatchService = dispatchService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var slots = await _db.Slots
            .AsNoTracking()
            .OrderBy(s => s.Date)
            .ThenBy(s => s.StartTime)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);

        var couriers = await _db.Couriers
            .AsNoTracking()
            .OrderBy(c => c.Id)
            .ToListAsync(cancellationToken);

        var orders = await _db.Orders
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var slotById = slots.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        var courierById = couriers.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var ordersByCourier = orders
            .Where(o => !string.IsNullOrWhiteSpace(o.CourierId))
            .GroupBy(o => o.CourierId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var loads = couriers
            .Select(c =>
            {
                ordersByCourier.TryGetValue(c.Id, out var assigned);
                assigned ??= [];
                return new CourierLoadViewModel(
                    c,
                    assigned.Count(o => o.Status != OrderStatus.Delivered),
                    assigned.Count);
            })
            .ToList();

        var orderedOrders = orders
            .OrderBy(o => slotById.TryGetValue(o.SlotId, out var slot) ? slot.Date : DateOnly.MaxValue)
            .ThenBy(o => slotById.TryGetValue(o.SlotId, out var slot) ? slot.StartTime : TimeOnly.MaxValue)
            .ThenBy(o => o.Id, StringComparer.Ordinal)
            .ToList();

        return View(new DispatchViewModel
        {
            Slots = slots,
            Couriers = couriers,
            Orders = orderedOrders,
            SlotById = slotById,
            CourierById = courierById,
            CourierLoads = loads,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(string? orderId, string? courierId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(orderId))
        {
            this.Report("DispatchError", "Не указан заказ для назначения курьера.");
            return RedirectToAction(nameof(Index));
        }

        var outcome = await _dispatchService.AssignCourierAsync(orderId, courierId, cancellationToken);
        if (!outcome.OrderFound || outcome.HasConflicts)
        {
            SetConflict(outcome);
            return RedirectToAction(nameof(Index));
        }

        var order = outcome.Order!;
        var slot = outcome.Slot!;
        this.Report("DispatchSuccess", outcome.Courier is null
            ? $"Курьер снят с заказа «{order.Id}» (слот «{slot.Id}»)."
            : $"Курьер «{outcome.Courier.Id}» назначен на заказ «{order.Id}» (слот «{slot.Id}», {ScheduleFormat.Window(slot)}).", success: true);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(string? orderId, string? targetSlotId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(orderId))
        {
            this.Report("DispatchError", "Не указан заказ для переноса.");
            return RedirectToAction(nameof(Index));
        }

        var outcome = await _dispatchService.MoveOrderAsync(orderId, targetSlotId, cancellationToken);
        if (!outcome.OrderFound || outcome.HasConflicts)
        {
            SetConflict(outcome);
            return RedirectToAction(nameof(Index));
        }

        var order = outcome.Order!;
        var slot = outcome.Slot!;
        this.Report("DispatchSuccess", outcome.Applied
            ? $"Заказ «{order.Id}» перенесён в слот «{slot.Id}» ({ScheduleFormat.Window(slot)})."
            : $"Заказ «{order.Id}» уже находится в слоте «{slot.Id}».", success: true);

        return RedirectToAction(nameof(Index));
    }

    private void SetConflict(AssignmentOutcome outcome)
    {
        var prefix = outcome.Order is null ? "" : $"Заказ {outcome.Order.Id}. ";
        this.Report("DispatchConflict", prefix + string.Join(
            "\n",
            outcome.Conflicts.Select(c =>
                $"{ConflictService.Describe(c.Kind)} · {c.Code} — {c.Message}")));
    }
}
