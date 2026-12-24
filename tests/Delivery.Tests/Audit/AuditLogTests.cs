using Delivery.Core.Audit;
using Delivery.Core.Entities;

namespace Delivery.Tests.Audit;

public class AuditLogTests
{
    [Theory]
    [InlineData(200)]
    [InlineData(201)]
    [InlineData(204)]
    [InlineData(302)]
    [InlineData(304)]
    public void Classify_SuccessCodes_ReturnsSuccess(int statusCode)
    {
        Assert.Equal(AuditResult.Success, AuditResultClassifier.Classify(statusCode));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public void Classify_UnauthorizedOrForbidden_ReturnsDenied(int statusCode)
    {
        Assert.Equal(AuditResult.Denied, AuditResultClassifier.Classify(statusCode));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(409)]
    [InlineData(500)]
    [InlineData(503)]
    public void Classify_ClientAndServerErrors_ReturnsFailed(int statusCode)
    {
        Assert.Equal(AuditResult.Failed, AuditResultClassifier.Classify(statusCode));
    }

    [Theory]
    [InlineData("Home", "Index", "Главная страница")]
    [InlineData("Home", "Error", "Страница ошибки")]
    [InlineData("Dispatch", "Index", "Диспетчерская")]
    [InlineData("Dispatch", "Assign", "Назначение курьера")]
    [InlineData("Dispatch", "Move", "Перенос заказа")]
    [InlineData("Import", "Upload", "Загрузка и импорт Excel")]
    [InlineData("Import", "Details", "Отчёт об импорте")]
    [InlineData("Access", "Add", "Добавление IP-адреса")]
    [InlineData("Access", "Update", "Изменение роли или TTL")]
    [InlineData("Access", "Delete", "Удаление IP-адреса")]
    [InlineData("MyOrders", "Index", "Мои заказы")]
    [InlineData("Audit", "Index", "Аудит-журнал")]
    [InlineData("dispatch", "assign", "Назначение курьера")]
    [InlineData("  Dispatch ", " Move ", "Перенос заказа")]
    public void Describe_KnownRoutes_ReturnsHumanReadableTitle(string controller, string action, string expected)
    {
        Assert.Equal(expected, AuditActionCatalog.Describe(controller, action));
    }

    [Theory]
    [InlineData("Reports", "Export", "Reports/Export")]
    [InlineData("Unknown", "Action", "Unknown/Action")]
    public void Describe_UnknownRoute_ReturnsControllerAndAction(string controller, string action, string expected)
    {
        Assert.Equal(expected, AuditActionCatalog.Describe(controller, action));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Home", null)]
    [InlineData(null, "Index")]
    [InlineData("", "Index")]
    [InlineData("   ", "Index")]
    public void Describe_MissingRouteValues_ReturnsUnknownRoute(string? controller, string? action)
    {
        Assert.Equal(AuditActionCatalog.UnknownRoute, AuditActionCatalog.Describe(controller, action));
    }
}
