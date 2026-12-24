using System.Globalization;
using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Core.Security;
using Delivery.Core.Services;
using Delivery.Web.Models;
using Delivery.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Controllers;

[RequireIpRole(IpRole.Admin)]
public class AccessController : Controller
{
    private readonly AppDbContext _db;
    private readonly IpAccessAdminService _accessService;
    private readonly ClientContext _client;
    private readonly TimeProvider _timeProvider;

    public AccessController(
        AppDbContext db,
        IpAccessAdminService accessService,
        ClientContext client,
        TimeProvider timeProvider)
    {
        _db = db;
        _accessService = accessService;
        _client = client;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var entries = await _db.IpAccessEntries
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var rows = entries
            .Select(entry => new AccessEntryRowViewModel
            {
                Entry = entry,
                Decision = IpAccessPolicy.Evaluate(entry, now),
                IsCurrent = string.Equals(entry.IpAddress, _client.IpAddress, StringComparison.OrdinalIgnoreCase),
            })
            .OrderByDescending(row => row.IsCurrent)
            .ThenBy(row => row.Entry.Role)
            .ThenBy(row => row.Entry.IpAddress, StringComparer.Ordinal)
            .ToList();

        return View(new AccessIndexViewModel
        {
            Entries = rows,
            Clients = await _db.Orders.Select(o => o.ClientName)
                .Distinct().OrderBy(name => name).ToListAsync(cancellationToken),
            CurrentIp = _client.IpAddress,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(
        string? ipAddress,
        string? role,
        string? device,
        string? comment,
        string? ttlHours,
        string? clientName,
        CancellationToken cancellationToken)
    {
        if (!TryParseRole(role, out var parsedRole))
        {
            this.Report("AccessError", "Выберите роль: Администратор, Клиент или Запрещён.");
            return RedirectToAction(nameof(Index));
        }

        if (!TryParseTtl(ttlHours, out var ttl, out var ttlError))
        {
            this.Report("AccessError", ttlError);
            return RedirectToAction(nameof(Index));
        }

        var result = await _accessService.AddAsync(ipAddress, parsedRole, device, comment, ttl, clientName, cancellationToken);
        SetResult(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(
        int id,
        string? role,
        string? ttlHours,
        string? clientName,
        CancellationToken cancellationToken)
    {
        if (!TryParseRole(role, out var parsedRole))
        {
            this.Report("AccessError", "Выберите роль: Администратор, Клиент или Запрещён.");
            return RedirectToAction(nameof(Index));
        }

        if (!TryParseTtl(ttlHours, out var ttl, out var ttlError))
        {
            this.Report("AccessError", ttlError);
            return RedirectToAction(nameof(Index));
        }

        var result = await _accessService.UpdateAsync(id, parsedRole, ttl, clientName, _client.IpAddress, cancellationToken);
        SetResult(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _accessService.DeleteAsync(id, _client.IpAddress, cancellationToken);
        SetResult(result);
        return RedirectToAction(nameof(Index));
    }

    private void SetResult(AccessOperationResult result) =>
        this.Report(result.Success ? "AccessSuccess" : "AccessError", result.Message, result.Success);

    private static bool TryParseRole(string? text, out IpRole role)
    {
        role = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        switch (text.Trim().ToLowerInvariant())
        {
            case "admin":
            case "администратор":
                role = IpRole.Admin;
                return true;
            case "client":
            case "клиент":
                role = IpRole.Client;
                return true;
            case "denied":
            case "запрещён":
            case "запрещен":
                role = IpRole.Denied;
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseTtl(string? text, out int? ttl, out string error)
    {
        ttl = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return true;

        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ||
            value is <= 0 or > IpAccessAdminService.MaxTtlHours)
        {
            error = $"TTL должен быть целым числом от 1 до {IpAccessAdminService.MaxTtlHours} часов или пустым (бессрочно).";
            return false;
        }

        ttl = value;
        return true;
    }
}
