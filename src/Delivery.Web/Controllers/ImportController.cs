using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Core.Import;
using Delivery.Web.Models;
using Delivery.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Controllers;

[RequireIpRole(IpRole.Admin)]
public class ImportController : Controller
{
    public const string DemoFileName = "Вариант-03-Доставка.xlsx";
    private const long MaxFileSizeBytes = 10 * 1024 * 1024;

    private readonly AppDbContext _db;
    private readonly ImportService _importService;
    private readonly ClientContext _client;
    private readonly ILogger<ImportController> _logger;

    public ImportController(
        AppDbContext db,
        ImportService importService,
        ClientContext client,
        ILogger<ImportController> logger)
    {
        _db = db;
        _importService = importService;
        _client = client;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var runs = await _db.ImportRuns
            .AsNoTracking()
            .OrderByDescending(r => r.Id)
            .Take(20)
            .ToListAsync(cancellationToken);
        return View(runs);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxFileSizeBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeBytes + 1024 * 1024)]
    public async Task<IActionResult> Upload(IFormFile? file, bool useDemo, CancellationToken cancellationToken)
    {
        Stream? stream = null;
        string fileName;

        try
        {
            if (useDemo)
            {
                var demoPath = Path.Combine(AppContext.BaseDirectory, "App_Data", DemoFileName);
                if (!System.IO.File.Exists(demoPath))
                {
                    this.Report("ImportError", $"Демо-файл «{DemoFileName}» не найден рядом с приложением.");
                    return RedirectToAction(nameof(Index));
                }

                stream = System.IO.File.OpenRead(demoPath);
                fileName = DemoFileName;
            }
            else
            {
                if (file is null || file.Length == 0)
                {
                    this.Report("ImportError", "Выберите файл Excel (.xlsx) для импорта.");
                    return RedirectToAction(nameof(Index));
                }

                if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
                {
                    this.Report("ImportError", "Поддерживаются только файлы Excel в формате .xlsx.");
                    return RedirectToAction(nameof(Index));
                }

                if (file.Length > MaxFileSizeBytes)
                {
                    this.Report("ImportError", "Файл больше 10 МБ — уменьшите его и повторите импорт.");
                    return RedirectToAction(nameof(Index));
                }

                stream = file.OpenReadStream();
                fileName = file.FileName;
            }

            await using (stream)
            {
                var ip = _client.IpAddress;
                var run = await _importService.ImportAsync(stream, fileName, ip, cancellationToken);
                this.Report("ImportSuccess", $"Импорт «{run.FileName}» завершён: принято {run.AcceptedRows} из {run.TotalRows} строк, строк с ошибками — {run.ErrorCount}, строк с конфликтами — {run.ConflictCount}.", success: true);
                return RedirectToAction(nameof(Details), new { id = run.Id });
            }
        }
        catch (ImportFormatException ex)
        {
            this.Report("ImportError", ex.Message);
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка импорта файла {FileName}", useDemo ? DemoFileName : file?.FileName);
            this.Report("ImportError", "Не удалось сохранить импорт. Проверьте журнал приложения.");
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var run = await _db.ImportRuns
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (run is null) return NotFound();

        var issues = await _db.ImportIssues
            .AsNoTracking()
            .Where(i => i.ImportRunId == id)
            .ToListAsync(cancellationToken);

        string[] sheetOrder =
        [
            ExcelImportParser.OrdersSheet,
            ExcelImportParser.CouriersSheet,
            ExcelImportParser.SlotsSheet,
            ExcelImportParser.IpSheet,
        ];

        var orderedIssues = issues
            .OrderBy(i => Array.IndexOf(sheetOrder, i.Sheet) is var index && index >= 0 ? index : int.MaxValue)
            .ThenBy(i => i.RowNumber)
            .ThenBy(i => i.Id)
            .ToList();

        return View(new ImportDetailsViewModel
        {
            Run = run,
            SheetStats = ImportSheetStatsJson.Deserialize(run.SheetStatsJson),
            Issues = orderedIssues,
        });
    }
}
