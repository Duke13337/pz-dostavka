using System.Diagnostics;
using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Web.Models;
using Delivery.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Controllers;

[RequireIpRole(IpRole.Admin, IpRole.Client)]
public class HomeController : Controller
{
    private readonly AppDbContext _db;
    private readonly ClientContext _client;

    public HomeController(AppDbContext db, ClientContext client)
    {
        _db = db;
        _client = client;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        // Клиентскую зону отделяем от админ-панели: телефон попадает на страницу «Мои заказы».
        if (_client.IsClient)
        {
            return RedirectToAction("Index", "MyOrders");
        }

        var model = new HomeViewModel
        {
            SlotsCount = await _db.Slots.CountAsync(cancellationToken),
            CouriersCount = await _db.Couriers.CountAsync(cancellationToken),
            OrdersCount = await _db.Orders.CountAsync(cancellationToken),
            UnassignedCount = await _db.Orders.CountAsync(o => o.CourierId == null && o.Status != OrderStatus.Delivered, cancellationToken),
            IpEntriesCount = await _db.IpAccessEntries.CountAsync(cancellationToken),
            LastImport = await _db.ImportRuns
                .AsNoTracking()
                .OrderByDescending(r => r.Id)
                .FirstOrDefaultAsync(cancellationToken),
        };
        return View(model);
    }

    [AllowAnonymousIp]
    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymousIp]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
