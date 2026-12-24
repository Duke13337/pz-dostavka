using Delivery.Core.Data;
using Delivery.Core.Import;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Web.Infrastructure;

/// <summary>
/// Подготовка базы при старте приложения: применяет миграции, а если база пустая —
/// импортирует демо-файл варианта. Благодаря этому стек docker-compose поднимается
/// с рабочими данными одной командой, а ручной импорт через /Import остаётся доступен.
/// </summary>
public static class DbInitializer
{
    public const string DemoFileName = "Вариант-03-Доставка.xlsx";

    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DbInitializer));

        await db.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Миграции базы данных применены.");

        var hasData = await db.IpAccessEntries.AnyAsync(cancellationToken)
            || await db.ImportRuns.AnyAsync(cancellationToken)
            || await db.Orders.AnyAsync(cancellationToken);
        if (hasData) return;

        var demoPath = Path.Combine(AppContext.BaseDirectory, "App_Data", DemoFileName);
        if (!File.Exists(demoPath))
        {
            logger.LogWarning("Демо-файл {DemoPath} не найден, стартовый импорт пропущен.", demoPath);
            return;
        }

        try
        {
            var importService = scope.ServiceProvider.GetRequiredService<ImportService>();
            await using var stream = File.OpenRead(demoPath);
            var run = await importService.ImportAsync(stream, DemoFileName, "127.0.0.1", cancellationToken);
            logger.LogInformation(
                "Стартовый импорт {FileName}: принято {Accepted} из {Total} строк, ошибок — {Errors}, конфликтов — {Conflicts}.",
                run.FileName,
                run.AcceptedRows,
                run.TotalRows,
                run.ErrorCount,
                run.ConflictCount);
        }
        catch (Exception ex)
        {
            // База остаётся пустой, но приложение запускается: администратор может импортировать файл вручную.
            logger.LogError(ex, "Стартовый импорт демо-файла не выполнен.");
        }
    }
}
