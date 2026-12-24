using System.Net;
using Delivery.Core.Data;
using Delivery.Core.Entities;
using Delivery.Core.Import;
using Delivery.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Delivery.Tests.Integration;

/// <summary>
/// Интеграционные тесты на настоящем PostgreSQL: приложение поднимается целиком
/// (Program.cs, миграции, стартовый импорт Excel, middleware IP-доступа и аудита),
/// запросы идут через HTTP-конвейер TestServer, а конкурентное назначение курьера
/// проверяется двумя независимыми DI-скоупами с реальными транзакциями и блокировками.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class IntegrationTests
{
    private const string AdminIp = "127.0.0.1";
    private const string ClientIp = "192.168.4.25";
    private const string UnknownIp = "203.0.113.77";

    private const string Zone = "Тест-зона";
    private const string SlotMorningId = "T-901";
    private const string SlotOverlapId = "T-902";
    private const string CourierId = "T-K1";
    private const string OrderAId = "T-1001";
    private const string OrderBId = "T-1002";

    private readonly IntegrationTestFixture _fixture;

    public IntegrationTests(IntegrationTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Import_report_roles_audit_and_xff_protection_work_end_to_end()
    {
        using var client = _fixture.CreateClient();

        // У тестов общая БД, учитываем только обращения этого сценария.
        var startId = await QueryDbAsync(db => db.AuditLogs.MaxAsync(a => (long?)a.Id)) ?? 0;

        // 1. Стартовый импорт Excel: отчёт доступен администратору, корректные данные — в БД.
        var report = await GetAsync(client, "/Import/Details/1", AdminIp);
        Assert.Equal(HttpStatusCode.OK, report.Status);
        Assert.Contains("Отчёт об импорте", report.Body);
        Assert.Contains("конфликтов — 2 (строк в отчёте конфликтов — 3)", report.Body);
        Assert.Contains("ошибок — 2 (из них ошибок слота — 1)", report.Body);

        var counts = await QueryDbAsync(async db => new
        {
            Runs = await db.ImportRuns.CountAsync(),
            Orders = await db.Orders.CountAsync(),
            Slots = await db.Slots.CountAsync(),
            Couriers = await db.Couriers.CountAsync(),
            Ips = await db.IpAccessEntries.CountAsync(),
            Issues = await db.ImportIssues.CountAsync(),
        });
        Assert.Equal(1, counts.Runs);
        Assert.Equal(24, counts.Orders);
        Assert.Equal(13, counts.Slots);
        Assert.Equal(8, counts.Couriers);
        Assert.Equal(4, counts.Ips);
        Assert.Equal(5, counts.Issues);

        // 2. Администратор с localhost открывает главную и диспетчерскую.
        var adminHome = await GetAsync(client, "/", AdminIp);
        Assert.Equal(HttpStatusCode.OK, adminHome.Status);
        Assert.Contains("Доставка: слоты и курьеры", adminHome.Body);

        var adminDispatch = await GetAsync(client, "/Dispatch", AdminIp);
        Assert.Equal(HttpStatusCode.OK, adminDispatch.Status);
        Assert.Contains("Диспетчерская", adminDispatch.Body);

        // 3. Телефон (роль «Клиент») уходит на /MyOrders и видит состав заказа, окно и курьера.
        var clientRoot = await GetAsync(client, "/", ClientIp);
        Assert.Equal(HttpStatusCode.Redirect, clientRoot.Status);
        Assert.Contains("MyOrders", clientRoot.Location ?? string.Empty);

        var unbound = await GetAsync(client, "/MyOrders", ClientIp);
        Assert.Contains("пока не выбран покупатель", unbound.Body);
        Assert.DoesNotContain("З-1008", unbound.Body);
        var entryId = await QueryDbAsync(db =>
            db.IpAccessEntries.Where(e => e.IpAddress == ClientIp).Select(e => e.Id).SingleAsync());
        await SubmitAdminForm(client, "/Access", "/Access/Update", new()
        {
            ["id"] = entryId.ToString(), ["role"] = "Client", ["ttlHours"] = "24",
            ["clientName"] = "Ильина В. Г.",
        });
        var myOrders = await GetAsync(client, "/MyOrders", ClientIp);
        Assert.DoesNotContain("Гринёва М. О.", myOrders.Body);
        Assert.DoesNotContain("<select", myOrders.Body);
        var other = Uri.EscapeDataString("Гринёва М. О.");
        var clientView = await GetAsync(client, $"/MyOrders?client={other}", ClientIp);
        Assert.Contains("З-1008", clientView.Body);
        Assert.DoesNotContain("З-1004", clientView.Body);
        var preview = await GetAsync(client, $"/MyOrders?client={other}", AdminIp);
        Assert.Contains("З-1004", preview.Body);
        Assert.Equal(HttpStatusCode.OK, myOrders.Status);
        Assert.Contains("Мои заказы", myOrders.Body);
        Assert.Contains("З-1008", myOrders.Body);
        Assert.Contains("Курьер назначен", myOrders.Body);
        Assert.Contains("Громов А. П.", myOrders.Body);

        // 4. Клиенту закрыта диспетчерская: 403 от слоя авторизации.
        var clientDispatch = await GetAsync(client, "/Dispatch", ClientIp);
        Assert.Equal(HttpStatusCode.Forbidden, clientDispatch.Status);
        Assert.Contains("Недостаточно прав", clientDispatch.Body);

        // Подмена X-Forwarded-For / X-Real-IP не делает клиента администратором:
        // TestServer не входит в KnownProxies, поэтому forwarded-заголовки игнорируются.
        var forgedDispatch = await GetAsync(client, "/Dispatch", ClientIp, forwardedFor: AdminIp);
        Assert.Equal(HttpStatusCode.Forbidden, forgedDispatch.Status);
        Assert.Contains("Недостаточно прав", forgedDispatch.Body);

        // 5. Неизвестный IP получает 403 от IP-фильтра.
        var unknown = await GetAsync(client, "/", UnknownIp);
        Assert.Equal(HttpStatusCode.Forbidden, unknown.Status);
        Assert.Contains("IP-адрес отсутствует в списке доступа", unknown.Body);

        // 6. Аудит-журнал: оба отказа клиенту записаны с реальным IP, а не с подменённым 127.0.0.1.
        var clientDenialsRecorded = await WaitForAsync(() => QueryDbAsync(async db =>
            await db.AuditLogs.CountAsync(a => a.Id > startId &&
                a.IpAddress == ClientIp
                && a.Path == "/Dispatch"
                && a.Result == AuditResult.Denied
                && a.StatusCode == 403
                && a.Role == "Клиент") == 2));
        Assert.True(clientDenialsRecorded, "Оба отказа клиенту в /Dispatch должны попасть в аудит с IP 192.168.4.25.");

        Assert.Equal(1, await QueryDbAsync(db => db.AuditLogs.CountAsync(a => a.Id > startId &&
            a.IpAddress == AdminIp
            && a.Path == "/Import/Details/1"
            && a.Action == "Отчёт об импорте"
            && a.Result == AuditResult.Success
            && a.StatusCode == 200)));

        Assert.Equal(0, await QueryDbAsync(db => db.AuditLogs.CountAsync(a => a.Id > startId &&
            a.IpAddress == AdminIp
            && a.Path == "/Dispatch"
            && a.Result == AuditResult.Denied)));

        // Администратором по /Dispatch был только настоящий запрос с 127.0.0.1, без подмены.
        Assert.Equal(1, await QueryDbAsync(db => db.AuditLogs.CountAsync(a => a.Id > startId &&
            a.IpAddress == AdminIp
            && a.Path == "/Dispatch"
            && a.Result == AuditResult.Success)));

        Assert.Equal(1, await QueryDbAsync(db => db.AuditLogs.CountAsync(a => a.Id > startId &&
            a.IpAddress == UnknownIp
            && a.Path == "/"
            && a.Role == "Нет доступа"
            && a.Result == AuditResult.Denied
            && a.StatusCode == 403
            && a.Details == "IP-адрес отсутствует в списке доступа.")));
    }

    [Fact]
    public async Task Concurrent_courier_assignment_allows_exactly_one_dispatcher()
    {
        await RemoveConcurrencyFixtureAsync();

        try
        {
            // Два заказа в пересекающихся окнах [10:00, 12:00) и [11:00, 13:00) одной зоны,
            // свободный курьер той же зоны.
            var day = new DateOnly(2030, 1, 15);
            await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                db.Slots.AddRange(
                    new Slot
                    {
                        Id = SlotMorningId,
                        Date = day,
                        StartTime = new TimeOnly(10, 0),
                        EndTime = new TimeOnly(12, 0),
                        Zone = Zone,
                        Capacity = 5,
                    },
                    new Slot
                    {
                        Id = SlotOverlapId,
                        Date = day,
                        StartTime = new TimeOnly(11, 0),
                        EndTime = new TimeOnly(13, 0),
                        Zone = Zone,
                        Capacity = 5,
                    });

                db.Couriers.Add(new Courier
                {
                    Id = CourierId,
                    FullName = "Тестовый Курьер",
                    Phone = "+7-000-000-00-00",
                    Transport = "Тест",
                    Zone = Zone,
                    Capacity = 5,
                });

                db.Orders.AddRange(
                    new Order
                    {
                        Id = OrderAId,
                        ClientName = "Тест",
                        Address = "Тестовый адрес",
                        Zone = Zone,
                        SlotId = SlotMorningId,
                        CourierId = null,
                        WeightKg = 1m,
                        Amount = 100m,
                        Status = OrderStatus.New,
                    },
                    new Order
                    {
                        Id = OrderBId,
                        ClientName = "Тест",
                        Address = "Тестовый адрес",
                        Zone = Zone,
                        SlotId = SlotOverlapId,
                        CourierId = null,
                        WeightKg = 1m,
                        Amount = 100m,
                        Status = OrderStatus.New,
                    });

                await db.SaveChangesAsync();
            }

            // Два «диспетчера» — два независимых DI-скоупа (как два параллельных HTTP-запроса).
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            async Task<AssignmentOutcome> AssignAsync(string orderId)
            {
                await gate.Task;
                await using var scope = _fixture.Factory.Services.CreateAsyncScope();
                var dispatchService = scope.ServiceProvider.GetRequiredService<DispatchService>();
                return await dispatchService.AssignCourierAsync(orderId, CourierId);
            }

            var firstTask = AssignAsync(OrderAId);
            var secondTask = AssignAsync(OrderBId);
            gate.SetResult();
            var outcomes = await Task.WhenAll(firstTask, secondTask);

            // Ровно одно назначение прошло; второе получило конфликт «курьер занят» до записи.
            var applied = Assert.Single(outcomes, o => o.Applied);
            var rejected = Assert.Single(outcomes, o => !o.Applied);
            Assert.True(rejected.OrderFound);

            var conflict = Assert.Single(rejected.Conflicts, c => c.Kind == ConflictKind.CourierBusy);
            Assert.Equal(ImportIssueCodes.CourierOverlap, conflict.Code);
            Assert.Equal("Курьер занят", ConflictService.Describe(conflict.Kind));

            // В БД курьер назначен только на один из двух заказов.
            var savedOrders = await QueryDbAsync(db => db.Orders
                .AsNoTracking()
                .Where(o => o.Id == OrderAId || o.Id == OrderBId)
                .ToListAsync());
            Assert.Equal(1, savedOrders.Count(o => o.CourierId == CourierId));
            Assert.Equal(1, savedOrders.Count(o => o.CourierId == null));
            Assert.Equal(applied.Order!.Id, savedOrders.Single(o => o.CourierId == CourierId).Id);
        }
        finally
        {
            await RemoveConcurrencyFixtureAsync();
        }
    }

    [Fact]
    public async Task Dispatch_post_records_rejected_and_accepted_operations_with_the_same_http_status()
    {
        using var client = _fixture.CreateClient();
        try
        {
            foreach (var courier in new[] { "К-1", "К-7" })
            {
                await SubmitAdminForm(client, "/Dispatch", "/Dispatch/Assign", new()
                {
                    ["orderId"] = "З-1009", ["courierId"] = courier,
                });
                var saved = await QueryDbAsync(db =>
                    db.Orders.Where(o => o.Id == "З-1009").Select(o => o.CourierId).SingleAsync());
                Assert.Equal(courier == "К-1" ? null : "К-7", saved);
            }

            var audit = await QueryDbAsync(db => db.AuditLogs
                .Where(a => a.Path == "/Dispatch/Assign" && a.Method == "POST")
                .OrderBy(a => a.Id).ToListAsync());
            Assert.Equal(2, audit.Count);
            Assert.All(audit, a => Assert.Equal(302, a.StatusCode));
            Assert.Equal(AuditResult.Failed, audit[0].Result);
            Assert.Contains("courier_overlap", audit[0].Details);
            Assert.Equal(AuditResult.Success, audit[1].Result);
            Assert.Contains("К-7", audit[1].Details);
        }
        finally
        {
            await QueryDbAsync(db => db.Orders.Where(o => o.Id == "З-1009")
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.CourierId, (string?)null)));
        }
    }

    [Fact]
    public async Task Two_moves_into_last_slot_place_only_accept_one_order()
    {
        const string slotId = "T-LAST";
        await using var setup = _fixture.Factory.Services.CreateAsyncScope();
        var db = setup.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Slots.Add(new Slot
        {
            Id = slotId, Zone = "Центр", Date = new DateOnly(2030, 2, 1),
            StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(12, 0), Capacity = 1,
        });
        await db.SaveChangesAsync();
        try
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<AssignmentOutcome> Move(string id)
            {
                await gate.Task;
                await using var scope = _fixture.Factory.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<DispatchService>().MoveOrderAsync(id, slotId);
            }

            var a = Move("З-1019");
            var b = Move("З-1021");
            gate.SetResult();
            var results = await Task.WhenAll(a, b);
            Assert.Single(results, r => r.Applied);
            Assert.Single(results, r => r.Conflicts.Any(c => c.Kind == ConflictKind.SlotFull));
            Assert.Equal(1, await db.Orders.CountAsync(o => o.SlotId == slotId));
        }
        finally
        {
            await db.Orders.Where(o => o.SlotId == slotId)
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.SlotId, "С-2022"));
            await db.Slots.Where(s => s.Id == slotId).ExecuteDeleteAsync();
        }
    }

    private static async Task SubmitAdminForm(HttpClient client, string page, string path, Dictionary<string, string> fields)
    {
        var form = await GetAsync(client, page, AdminIp);
        Assert.Equal(HttpStatusCode.OK, form.Status);
        var token = System.Text.RegularExpressions.Regex.Match(form.Body,
            """name="__RequestVerificationToken"[^>]*value="([^"]+)""");
        Assert.True(token.Success);
        fields["__RequestVerificationToken"] = token.Groups[1].Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(fields) };
        request.Headers.Add(TestClientIpStartupFilter.HeaderName, AdminIp);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private async Task RemoveConcurrencyFixtureAsync()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Orders
            .Where(o => o.Id == OrderAId || o.Id == OrderBId)
            .ExecuteDeleteAsync();
        await db.Couriers
            .Where(c => c.Id == CourierId)
            .ExecuteDeleteAsync();
        await db.Slots
            .Where(s => s.Id == SlotMorningId || s.Id == SlotOverlapId)
            .ExecuteDeleteAsync();
    }

    private async Task<T> QueryDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await query(db);
    }

    private static async Task<bool> WaitForAsync(Func<Task<bool>> condition, int timeoutMs = 3000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true)
        {
            if (await condition()) return true;
            if (DateTime.UtcNow >= deadline) return false;
            await Task.Delay(50);
        }
    }

    private static async Task<ResponseSnapshot> GetAsync(
        HttpClient client,
        string path,
        string clientIp,
        string? forwardedFor = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation(TestClientIpStartupFilter.HeaderName, clientIp);
        if (forwardedFor is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
            request.Headers.TryAddWithoutValidation("X-Real-IP", forwardedFor);
        }

        using var response = await client.SendAsync(request);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        return new ResponseSnapshot(response.StatusCode, body, response.Headers.Location?.OriginalString);
    }

    private sealed record ResponseSnapshot(HttpStatusCode Status, string Body, string? Location);
}
