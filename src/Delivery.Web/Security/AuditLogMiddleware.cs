using Delivery.Core.Audit;
using Delivery.Core.Data;
using Delivery.Core.Entities;

namespace Delivery.Web.Security;

/// <summary>
/// Аудит-журнал всех запросов к приложению: IP, роль, действие, результат, время.
/// Запись делается в отдельном DI-скоупе после выполнения запроса, чтобы фиксировать и отказы 403,
/// и ошибки, и при этом не влиять на работу пользовательского DbContext.
/// </summary>
public sealed class AuditLogMiddleware
{
    private const int MaxIpLength = 45;
    private const int MaxRoleLength = 32;
    private const int MaxMethodLength = 10;
    private const int MaxPathLength = 500;
    private const int MaxActionLength = 200;
    private const int MaxDetailsLength = 2000;

    private readonly RequestDelegate _next;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AuditLogMiddleware> _logger;

    public AuditLogMiddleware(
        RequestDelegate next,
        IServiceScopeFactory scopeFactory,
        ILogger<AuditLogMiddleware> logger)
    {
        _next = next;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ClientContext client, TimeProvider timeProvider)
    {
        // CSS/JS/картинки не являются действиями пользователя и не записываются в журнал.
        if (StaticAssetPaths.IsStaticAsset(context.Request.Path))
        {
            await _next(context);
            return;
        }

        var failedWithException = false;
        try
        {
            await _next(context);
        }
        catch
        {
            failedWithException = true;
            throw;
        }
        finally
        {
            await WriteAsync(context, client, timeProvider, failedWithException);
        }
    }

    private async Task WriteAsync(
        HttpContext context,
        ClientContext client,
        TimeProvider timeProvider,
        bool failedWithException)
    {
        try
        {
            var statusCode = failedWithException
                ? StatusCodes.Status500InternalServerError
                : context.Response.StatusCode;
            // Ошибка HTTP всегда приоритетнее сообщения формы.
            var operation = statusCode < 400 ? context.Features.Get<OperationAudit>() : null;
            var result = operation?.Result ?? AuditResultClassifier.Classify(statusCode);
            var path = (context.Request.Path.Value ?? "/") + context.Request.QueryString.Value;

            string actionTitle;
            if (context.GetEndpoint() is null)
            {
                actionTitle = AuditActionCatalog.UnknownRoute;
            }
            else
            {
                var controller = context.Request.RouteValues["controller"]?.ToString();
                var action = context.Request.RouteValues["action"]?.ToString();
                actionTitle = AuditActionCatalog.Describe(controller, action);
            }

            var entry = new AuditLog
            {
                Timestamp = timeProvider.GetUtcNow(),
                IpAddress = Truncate(client.IpAddress, MaxIpLength),
                Role = Truncate(client.RoleTitle, MaxRoleLength),
                Method = Truncate(context.Request.Method.ToUpperInvariant(), MaxMethodLength),
                Path = Truncate(path, MaxPathLength),
                Action = Truncate(actionTitle, MaxActionLength),
                Result = result,
                StatusCode = statusCode,
                Details = TruncateOrNull(operation?.Details ?? BuildDetails(statusCode, client), MaxDetailsLength),
            };

            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AuditLogs.Add(entry);
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Сбой журналирования не должен ломать ответ пользователю.
            _logger.LogError(
                ex,
                "Не удалось записать аудит-журнал для {Method} {Path}",
                context.Request.Method,
                context.Request.Path);
        }
    }

    private static string? BuildDetails(int statusCode, ClientContext client)
    {
        return statusCode switch
        {
            StatusCodes.Status401Unauthorized => "Требуется авторизация.",
            StatusCodes.Status403Forbidden when !client.IsAllowed =>
                client.Decision.DenialMessage ?? "Доступ с этого IP-адреса запрещён.",
            StatusCodes.Status403Forbidden =>
                $"Недостаточно прав: роль «{client.RoleTitle}».",
            StatusCodes.Status400BadRequest => "Некорректный запрос (возможно, истёк токен формы).",
            StatusCodes.Status404NotFound => "Ресурс не найден.",
            StatusCodes.Status405MethodNotAllowed => "Метод не поддерживается.",
            >= 500 => "Ошибка на сервере.",
            _ => null,
        };
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string? TruncateOrNull(string? value, int maxLength) =>
        value is null ? null : Truncate(value, maxLength);
}
