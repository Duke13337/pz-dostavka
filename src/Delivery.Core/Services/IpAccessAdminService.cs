using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Core.Services;

/// <summary>Результат операции со списком доступа.</summary>
public sealed record AccessOperationResult(bool Success, string Message);

/// <summary>
/// Ручное управление белым списком IP: добавление, изменение роли/TTL и удаление привязки.
/// Все проверки выполняются до записи в БД; текущий IP администратора защищён от самоудаления и снятия роли.
/// </summary>
public sealed class IpAccessAdminService
{
    public const int MaxTtlHours = 24 * 365;

    private readonly AppDbContext _db;
    private readonly TimeProvider _timeProvider;

    public IpAccessAdminService(AppDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<AccessOperationResult> AddAsync(
        string? ipAddress,
        IpRole role,
        string? device,
        string? comment,
        int? ttlHours,
        string? clientName,
        CancellationToken cancellationToken = default)
    {
        if (!IpAddressHelper.TryParseIpv4(ipAddress, out var canonicalIp))
        {
            return Fail("Некорректный IPv4-адрес. Укажите четыре октета 0–255 без ведущих нулей, например 192.168.4.25.");
        }

        if (!IsValidRole(role))
        {
            return Fail("Недопустимая роль. Допустимые значения: Администратор, Клиент, Запрещён.");
        }

        if (!IsValidTtl(ttlHours))
        {
            return Fail(TtlErrorMessage);
        }

        var deviceValue = NormalizeText(device);
        var commentValue = NormalizeText(comment);
        if (deviceValue is { Length: > 200 }) return Fail("Поле «Устройство» длиннее 200 символов.");
        if (commentValue is { Length: > 500 }) return Fail("Поле «Комментарий» длиннее 500 символов.");

        var exists = await _db.IpAccessEntries
            .AnyAsync(e => e.IpAddress == canonicalIp, cancellationToken);
        if (exists)
        {
            return Fail($"IP-адрес «{canonicalIp}» уже есть в списке доступа — измените его роль или TTL в таблице.");
        }

        var buyer = role == IpRole.Client ? NormalizeText(clientName) : null;
        if (buyer is not null && !await _db.Orders.AnyAsync(o => o.ClientName == buyer, cancellationToken))
            return Fail("Покупатель отсутствует в текущем списке заказов.");

        var now = _timeProvider.GetUtcNow();
        var entry = new IpAccessEntry
        {
            IpAddress = canonicalIp,
            Role = role,
            ClientName = buyer,
            Device = deviceValue,
            Comment = commentValue,
            TtlHours = ttlHours,
            CreatedAt = now,
            ExpiresAt = ExpiresAt(now, ttlHours),
            LastSeenAt = null,
        };

        _db.IpAccessEntries.Add(entry);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok($"IP-адрес «{canonicalIp}» добавлен: роль «{RoleTitle(role)}», TTL — {TtlTitle(ttlHours)}.");
    }

    public async Task<AccessOperationResult> UpdateAsync(
        int id,
        IpRole role,
        int? ttlHours,
        string? clientName,
        string? currentIp,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidRole(role))
        {
            return Fail("Недопустимая роль. Допустимые значения: Администратор, Клиент, Запрещён.");
        }

        if (!IsValidTtl(ttlHours))
        {
            return Fail(TtlErrorMessage);
        }

        var entry = await _db.IpAccessEntries.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (entry is null)
        {
            return Fail("Запись о доступе не найдена (возможно, уже удалена).");
        }

        if (IsCurrentIp(entry.IpAddress, currentIp) && role != IpRole.Admin)
        {
            return Fail("Нельзя снять роль «Администратор» с текущего IP-адреса — это заблокирует доступ к панели управления.");
        }

        var buyer = role == IpRole.Client ? NormalizeText(clientName) : null;
        if (buyer is not null && !await _db.Orders.AnyAsync(o => o.ClientName == buyer, cancellationToken))
            return Fail("Покупатель отсутствует в текущем списке заказов.");

        var now = _timeProvider.GetUtcNow();
        entry.Role = role;
        entry.ClientName = buyer;
        entry.TtlHours = ttlHours;
        entry.ExpiresAt = ExpiresAt(now, ttlHours);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok($"IP-адрес «{entry.IpAddress}» обновлён: роль «{RoleTitle(role)}», TTL — {TtlTitle(ttlHours)}.");
    }

    public async Task<AccessOperationResult> DeleteAsync(
        int id,
        string? currentIp,
        CancellationToken cancellationToken = default)
    {
        var entry = await _db.IpAccessEntries.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (entry is null)
        {
            return Fail("Запись о доступе не найдена (возможно, уже удалена).");
        }

        if (IsCurrentIp(entry.IpAddress, currentIp))
        {
            return Fail("Нельзя удалить IP-адрес, с которого выполнен текущий вход: иначе доступ к панели будет потерян.");
        }

        _db.IpAccessEntries.Remove(entry);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok($"IP-адрес «{entry.IpAddress}» удалён из списка доступа.");
    }

    private static bool IsValidRole(IpRole role) => Enum.IsDefined(typeof(IpRole), role);

    private static bool IsValidTtl(int? ttlHours) => ttlHours is null or > 0 and <= MaxTtlHours;

    private static DateTimeOffset? ExpiresAt(DateTimeOffset now, int? ttlHours) =>
        ttlHours.HasValue ? now.AddHours(ttlHours.Value) : null;

    private static bool IsCurrentIp(string entryIp, string? currentIp) =>
        !string.IsNullOrWhiteSpace(currentIp) &&
        string.Equals(entryIp, currentIp.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string RoleTitle(IpRole role) => role switch
    {
        IpRole.Admin => "Администратор",
        IpRole.Client => "Клиент",
        IpRole.Denied => "Запрещён",
        _ => role.ToString(),
    };

    private static string TtlTitle(int? ttlHours) => ttlHours.HasValue ? $"{ttlHours.Value} ч" : "бессрочно";

    private const string TtlErrorMessage = "TTL должен быть целым числом от 1 до 8760 часов или пустым (бессрочно).";

    private static AccessOperationResult Ok(string message) => new(true, message);

    private static AccessOperationResult Fail(string message) => new(false, message);
}
