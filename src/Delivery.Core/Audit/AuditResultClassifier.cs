using Delivery.Core.Entities;

namespace Delivery.Core.Audit;

/// <summary>Определяет результат запроса для аудит-журнала по HTTP-коду ответа.</summary>
public static class AuditResultClassifier
{
    public static AuditResult Classify(int statusCode) => statusCode switch
    {
        401 or 403 => AuditResult.Denied,
        >= 400 => AuditResult.Failed,
        _ => AuditResult.Success,
    };
}
