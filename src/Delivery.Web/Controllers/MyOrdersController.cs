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
    private readonly AppDbContext _db;
    private readonly ClientContext _client;

    public MyOrdersController(AppDbContext db, ClientContext clientContext)
    {
        _db = db;
        _client = clientContext;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "client")] string? client,
        CancellationToken cancellationToken)
    {
        // Для телефона источник имени только один — привязка, сохранённая администратором.
        var selected = _client.Entry?.ClientName;
        var clients = new List<string>();
        string? unknown = null;
        if (_client.IsAdmin)
        {
            clients = await _db.Orders.Select(o => o.ClientName)
                .Distinct().OrderBy(name => name).ToListAsync(cancellationToken);
            selected = clients.FirstOrDefault(name => name == client?.Trim());
            if (selected is null && !string.IsNullOrWhiteSpace(client)) unknown = client.Trim();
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
