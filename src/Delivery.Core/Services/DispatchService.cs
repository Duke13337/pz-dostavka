using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Core.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Delivery.Core.Services;

/// <summary>Итог попытки назначить курьера или перенести заказ в другое окно.</summary>
public sealed record AssignmentOutcome(
    bool OrderFound,
    Order? Order,
    Slot? Slot,
    Courier? Courier,
    IReadOnlyList<Conflict> Conflicts,
    bool Applied)
{
    public bool HasConflicts => Conflicts.Count > 0;
}

/// <summary>
/// Диспетчерские операции: назначение курьера на слот заказа и перенос заказа между окнами.
/// Конфликты проверяются через <see cref="ConflictService"/> до изменения БД. На время проверки и записи
/// заказ и задействованные курьеры блокируются (SELECT ... FOR UPDATE), поэтому два диспетчера не смогут
/// одновременно назначить одного курьера на пересекающиеся слоты.
/// </summary>
public sealed class DispatchService
{
    private readonly AppDbContext _db;
    private readonly ConflictService _conflicts;

    public DispatchService(AppDbContext db, ConflictService conflicts)
    {
        _db = db;
        _conflicts = conflicts;
    }

    /// <summary>Назначить курьера на слот заказа; пустой courierId снимает назначение.</summary>
    public Task<AssignmentOutcome> AssignCourierAsync(
        string orderId,
        string? courierId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            orderId,
            changeCourier: true,
            requestedCourierId: courierId,
            changeSlot: false,
            targetSlotId: null,
            cancellationToken: cancellationToken);

    /// <summary>Перенести заказ в другое окно (слот), сохранив назначенного курьера.</summary>
    public Task<AssignmentOutcome> MoveOrderAsync(
        string orderId,
        string? targetSlotId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            orderId,
            changeCourier: false,
            requestedCourierId: null,
            changeSlot: true,
            targetSlotId: targetSlotId,
            cancellationToken: cancellationToken);

    private async Task<AssignmentOutcome> ExecuteAsync(
        string orderId,
        bool changeCourier,
        string? requestedCourierId,
        bool changeSlot,
        string? targetSlotId,
        CancellationToken cancellationToken)
    {
        var orderKey = Normalize(orderId);
        if (orderKey is null) return OrderNotFound(orderId);

        IDbContextTransaction? transaction = null;
        if (_db.Database.IsRelational())
        {
            transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            // 1. Блокируем заказ: параллельные изменения одного заказа выполняются по очереди.
            var order = await LockOrderAsync(orderKey, cancellationToken);
            if (order is null)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                return OrderNotFound(orderId);
            }

            var targetCourierRaw = changeCourier ? Normalize(requestedCourierId) : order.CourierId;

            // 2. Приводим введённый ID курьера к каноническому виду и блокируем задействованных курьеров
            //    в детерминированном порядке (старый и новый), чтобы исключить гонку и взаимоблокировки.
            var knownCourierIds = await _db.Couriers
                .AsNoTracking()
                .Select(c => c.Id)
                .ToListAsync(cancellationToken);
            var targetCourierKey = targetCourierRaw is null
                ? null
                : knownCourierIds.FirstOrDefault(id => string.Equals(id, targetCourierRaw, StringComparison.OrdinalIgnoreCase))
                  ?? targetCourierRaw;

            if (_db.Database.IsRelational())
            {
                var courierLocks = new[] { order.CourierId, targetCourierKey }
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => id!.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .ToList();

                foreach (var courierKey in courierLocks)
                {
                    await _db.Couriers
                        .FromSqlInterpolated($"SELECT * FROM couriers WHERE id = {courierKey} FOR UPDATE")
                        .ToListAsync(cancellationToken);
                }
            }

            // Два переноса в один слот могут идти с разными курьерами или вообще без них.
            // Блокируем целевой слот до подсчёта свободных мест.
            if (changeSlot && _db.Database.IsRelational() && Normalize(targetSlotId) is { } requestedSlot)
            {
                var slotIds = await _db.Slots.Select(s => s.Id).ToListAsync(cancellationToken);
                var key = slotIds.FirstOrDefault(id => string.Equals(id, requestedSlot, StringComparison.OrdinalIgnoreCase));
                if (key is not null)
                    await _db.Slots.FromSqlInterpolated($"SELECT * FROM slots WHERE id = {key} FOR UPDATE")
                        .ToListAsync(cancellationToken);
            }

            // 3. Читаем актуальное состояние после получения блокировок и проверяем конфликты до записи.
            var slots = await _db.Slots.AsNoTracking().ToListAsync(cancellationToken);
            var couriers = await _db.Couriers.AsNoTracking().ToListAsync(cancellationToken);
            var orders = await _db.Orders.AsNoTracking().ToListAsync(cancellationToken);

            var check = _conflicts.CheckAssignment(
                order.Id,
                order.Zone,
                targetCourierRaw,
                changeSlot ? Normalize(targetSlotId) : order.SlotId,
                slots,
                couriers,
                orders);

            if (check.HasConflicts)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                return new AssignmentOutcome(true, order, check.Slot, check.Courier, check.Conflicts, Applied: false);
            }

            var canonicalCourierId = string.IsNullOrWhiteSpace(targetCourierRaw) ? null : check.Courier!.Id;
            var canonicalSlotId = check.Slot!.Id;
            var changed = false;

            if (changeCourier && !string.Equals(order.CourierId, canonicalCourierId, StringComparison.Ordinal))
            {
                order.CourierId = canonicalCourierId;
                changed = true;
            }

            if (changeSlot && !string.Equals(order.SlotId, canonicalSlotId, StringComparison.Ordinal))
            {
                order.SlotId = canonicalSlotId;
                changed = true;
            }

            if (changed) await _db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);

            return new AssignmentOutcome(true, order, check.Slot, check.Courier, [], changed);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            _db.ChangeTracker.Clear();
            throw;
        }
        finally
        {
            if (transaction is not null) await transaction.DisposeAsync();
        }
    }

    private async Task<Order?> LockOrderAsync(string orderId, CancellationToken cancellationToken)
    {
        if (_db.Database.IsRelational())
        {
            return await _db.Orders
                .FromSqlInterpolated($"SELECT * FROM orders WHERE id = {orderId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken);
        }

        return await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    private static AssignmentOutcome OrderNotFound(string? orderId) => new(
        OrderFound: false,
        Order: null,
        Slot: null,
        Courier: null,
        Conflicts:
        [
            new Conflict(
                ConflictKind.OrderNotFound,
                ImportIssueCodes.OrderNotFound,
                string.IsNullOrWhiteSpace(orderId)
                    ? "Заказ не указан."
                    : $"Заказ «{orderId.Trim()}» не найден."),
        ],
        Applied: false);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
