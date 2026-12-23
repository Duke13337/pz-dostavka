using System.Diagnostics;
using Delivery.Core.Data;
using Delivery.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _db;

    public HomeController(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var model = new HomeViewModel
        {
            SlotsCount = await _db.Slots.CountAsync(cancellationToken),
            CouriersCount = await _db.Couriers.CountAsync(cancellationToken),
            OrdersCount = await _db.Orders.CountAsync(cancellationToken),
            IpEntriesCount = await _db.IpAccessEntries.CountAsync(cancellationToken),
            LastImport = await _db.ImportRuns
                .AsNoTracking()
                .OrderByDescending(r => r.Id)
                .FirstOrDefaultAsync(cancellationToken),
        };
        return View(model);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
