using Delivery.Core.Data;
using Delivery.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Delivery.Core.Import;

/// <summary>
/// Применяет разобранный импорт к базе: сохраняет запуск и отчёт, заменяет справочники и заказы
/// актуальным содержимым файла, обновляет IP-доступ.
/// </summary>
public sealed class ImportService
{
    private readonly AppDbContext _db;
    private readonly ExcelImportParser _parser;
    private readonly TimeProvider _timeProvider;

    public ImportService(AppDbContext db, ExcelImportParser parser, TimeProvider timeProvider)
    {
        _db = db;
        _parser = parser;
        _timeProvider = timeProvider;
    }

    public async Task<ImportRun> ImportAsync(
        Stream fileStream,
        string fileName,
        string? importedByIp,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileStream);

        var startedAt = _timeProvider.GetUtcNow();
        var parsed = _parser.Parse(fileStream, startedAt);

        IDbContextTransaction? transaction = null;
        if (_db.Database.IsRelational())
        {
            transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            var run = new ImportRun
            {
                FileName = TruncateOrNull(Path.GetFileName(fileName), 260) ?? "файл.xlsx",
                StartedAt = startedAt,
                ImportedByIp = TruncateOrNull(importedByIp, 45),
                TotalRows = parsed.TotalRows,
                AcceptedRows = parsed.AcceptedRows,
                ErrorCount = parsed.ErrorCount,
                ConflictCount = parsed.ConflictCount,
                SheetStatsJson = ImportSheetStatsJson.Serialize(parsed.SheetStats),
            };
            _db.ImportRuns.Add(run);
            await _db.SaveChangesAsync(cancellationToken);

            // Повторный импорт заменяет справочники и заказы; история запусков и отчётов остаётся.
            await _db.Orders.ExecuteDeleteAsync(cancellationToken);
            await _db.Slots.ExecuteDeleteAsync(cancellationToken);
            await _db.Couriers.ExecuteDeleteAsync(cancellationToken);

            _db.Slots.AddRange(parsed.Slots);
            _db.Couriers.AddRange(parsed.Couriers);
            _db.Orders.AddRange(parsed.Orders);

            // IP-доступ обновляем по адресу: записи из файла перезаписываются, добавленные вручную — сохраняются.
            var incomingIps = parsed.IpAccessEntries.Select(e => e.IpAddress).ToList();
            List<IpAccessEntry> existingIps = incomingIps.Count == 0
                ? []
                : await _db.IpAccessEntries.Where(e => incomingIps.Contains(e.IpAddress)).ToListAsync(cancellationToken);

            foreach (var entry in parsed.IpAccessEntries)
            {
                var existing = existingIps.FirstOrDefault(e =>
                    string.Equals(e.IpAddress, entry.IpAddress, StringComparison.OrdinalIgnoreCase));
                if (existing is null)
                {
                    _db.IpAccessEntries.Add(entry);
                    continue;
                }

                if (entry.Role != IpRole.Client) existing.ClientName = null;
                existing.Role = entry.Role;
                existing.Device = entry.Device;
                existing.Comment = entry.Comment;
                existing.TtlHours = entry.TtlHours;
                existing.CreatedAt = entry.CreatedAt;
                existing.ExpiresAt = entry.ExpiresAt;
            }

            // Если покупатель исчез из нового файла, старую привязку нужно подтвердить заново.
            var names = parsed.Orders.Select(o => o.ClientName).ToHashSet(StringComparer.Ordinal);
            var boundEntries = await _db.IpAccessEntries
                .Where(e => e.ClientName != null).ToListAsync(cancellationToken);
            foreach (var bound in boundEntries)
            {
                if (bound.ClientName is not null && !names.Contains(bound.ClientName))
                    bound.ClientName = null;
            }

            foreach (var issue in parsed.Issues)
            {
                issue.ImportRunId = run.Id;
            }

            _db.ImportIssues.AddRange(parsed.Issues);

            run.CompletedAt = _timeProvider.GetUtcNow();
            await _db.SaveChangesAsync(cancellationToken);

            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            return run;
        }
        catch
        {
            _db.ChangeTracker.Clear();
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        finally
        {
            if (transaction is not null) await transaction.DisposeAsync();
        }
    }

    private static string? TruncateOrNull(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= maxLength ? value : value[..maxLength];
}
