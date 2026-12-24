using Delivery.Core.Entities;
using Microsoft.AspNetCore.Mvc;

namespace Delivery.Web.Security;

/// <summary>Результат действия формы до перенаправления пользователя на страницу.</summary>
public sealed record OperationAudit(AuditResult Result, string Details);

public static class OperationFeedback
{
    public static void Report(this Controller controller, string key, string message, bool success = false)
    {
        controller.TempData[key] = message;
        controller.HttpContext.Features.Set(new OperationAudit(
            success ? AuditResult.Success : AuditResult.Failed, message));
    }
}
