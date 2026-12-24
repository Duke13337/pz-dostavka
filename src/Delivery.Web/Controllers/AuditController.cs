using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Web.Models;
using Delivery.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Controllers;

[RequireIpRole(IpRole.Admin)]
public class AuditController : Controller
{
    private const int MaxFilterLength = 200;
    private const string LikeEscape = "\\";

    private readonly AppDbContext _db;
    private readonly TimeProvider _timeProvider;

    public AuditController(AppDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        [FromQuery] string? ip,
        [FromQuery] string? result,
        [FromQuery] string? role,
        [FromQuery] string? period,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var ipFilter = Normalize(ip);
        var resultFilter = NormalizeResult(result);
        var roleFilter = NormalizeRole(role);
        var periodFilter = NormalizePeriod(period);
        var searchFilter = Normalize(search);

        IQueryable<AuditLog> query = _db.AuditLogs.AsNoTracking();

        if (ipFilter is not null)
        {
            var pattern = ContainsPattern(ipFilter);
            query = query.Where(e => EF.Functions.ILike(e.IpAddress, pattern, LikeEscape));
        }

        if (resultFilter is not null)
        {
            var parsed = Enum.Parse<AuditResult>(resultFilter);
            query = query.Where(e => e.Result == parsed);
        }

        if (roleFilter is not null)
        {
            query = query.Where(e => e.Role == roleFilter);
        }

        if (periodFilter is not null)
        {
            var since = periodFilter switch
            {
                "1h" => now.AddHours(-1),
                "24h" => now.AddDays(-1),
                _ => now.AddDays(-7),
            };
            query = query.Where(e => e.Timestamp >= since);
        }

        if (searchFilter is not null)
        {
            var pattern = ContainsPattern(searchFilter);
            query = query.Where(e =>
                EF.Functions.ILike(e.Action, pattern, LikeEscape) ||
                EF.Functions.ILike(e.Path, pattern, LikeEscape) ||
                (e.Details != null && EF.Functions.ILike(e.Details, pattern, LikeEscape)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var deniedCount = await query.CountAsync(e => e.Result == AuditResult.Denied, cancellationToken);
        var failedCount = await query.CountAsync(e => e.Result == AuditResult.Failed, cancellationToken);
        var uniqueIpCount = await query.Select(e => e.IpAddress).Distinct().CountAsync(cancellationToken);

        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)AuditIndexViewModel.PageSize));
        var currentPage = Math.Clamp(page, 1, totalPages);

        var entries = await query
            .OrderByDescending(e => e.Timestamp)
            .ThenByDescending(e => e.Id)
            .Skip((currentPage - 1) * AuditIndexViewModel.PageSize)
            .Take(AuditIndexViewModel.PageSize)
            .ToListAsync(cancellationToken);

        return View(new AuditIndexViewModel
        {
            Ip = ipFilter,
            Result = resultFilter,
            Role = roleFilter,
            Period = periodFilter,
            Search = searchFilter,
            Page = currentPage,
            TotalCount = totalCount,
            DeniedCount = deniedCount,
            FailedCount = failedCount,
            UniqueIpCount = uniqueIpCount,
            Entries = entries.Select(e => new AuditLogRowViewModel { Entry = e }).ToList(),
        });
    }

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= MaxFilterLength ? trimmed : trimmed[..MaxFilterLength];
    }

    private static string? NormalizeResult(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Enum.TryParse<AuditResult>(value.Trim(), ignoreCase: true, out var parsed)) return null;
        return Enum.IsDefined(parsed) ? parsed.ToString() : null;
    }

    private static string? NormalizeRole(string? value)
    {
        var normalized = Normalize(value);
        if (normalized is null) return null;
        return AuditIndexViewModel.RoleOptions.Contains(normalized, StringComparer.Ordinal) ? normalized : null;
    }

    private static string? NormalizePeriod(string? value)
    {
        var normalized = Normalize(value)?.ToLowerInvariant();
        return normalized is "1h" or "24h" or "7d" ? normalized : null;
    }

    private static string ContainsPattern(string value)
    {
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }
}
