using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Web.Models;
using Delivery.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Controllers;

[RequireIpRole(IpRole.Client, IpRole.Admin)]
public class MyOrdersController : Controller
{
    private const string ClientCookieName = "delivery_client";
    private readonly AppDbContext _db;

    public MyOrdersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "client")] string? client,
        CancellationToken cancellationToken)
    {
        var clients = await _db.Orders
            .AsNoTracking()
            .Select(o => o.ClientName)
            .Distinct()
            .OrderBy(name => name)
            .ToListAsync(cancellationToken);

        string? selected = null;
        string? unknown = null;

        if (!string.IsNullOrWhiteSpace(client))
        {
            var requested = client.Trim();
            selected = clients.FirstOrDefault(name => string.Equals(name, requested, StringComparison.OrdinalIgnoreCase));
            if (selected is null)
            {
                unknown = requested;
            }
            else
            {
                Response.Cookies.Append(ClientCookieName, selected, new CookieOptions
                {
                    HttpOnly = true,
                    IsEssential = true,
                    SameSite = SameSiteMode.Lax,
                    MaxAge = TimeSpan.FromDays(30),
                });
            }
        }
        else if (Request.Cookies.TryGetValue(ClientCookieName, out var saved) && !string.IsNullOrWhiteSpace(saved))
        {
            selected = clients.FirstOrDefault(name => string.Equals(name, saved, StringComparison.OrdinalIgnoreCase));
        }

        var orderRows = new List<ClientOrderViewModel>();
        if (selected is not null)
        {
            var selectedName = selected;
            var orders = await _db.Orders
                .AsNoTracking()
                .Include(o => o.Slot)
                .Include(o => o.Courier)
                .Where(o => o.ClientName == selectedName)
                .ToListAsync(cancellationToken);

            orderRows = orders
                .OrderBy(o => o.Slot?.Date ?? DateOnly.MaxValue)
                .ThenBy(o => o.Slot?.StartTime ?? TimeOnly.MaxValue)
                .ThenBy(o => o.Id, StringComparer.Ordinal)
                .Select(o => new ClientOrderViewModel(o, o.Slot, o.Courier))
                .ToList();
        }

        return View(new MyOrdersViewModel
        {
            Clients = clients,
            SelectedClient = selected,
            UnknownClient = unknown,
            Orders = orderRows,
        });
    }
}
