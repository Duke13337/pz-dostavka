namespace Delivery.Core.Audit;

/// <summary>Человекочитаемые названия действий для аудит-журнала.</summary>
public static class AuditActionCatalog
{
    public const string UnknownRoute = "Неизвестный маршрут";

    private static readonly Dictionary<string, string> Titles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Home/Index"] = "Главная страница",
        ["Home/Privacy"] = "Политика конфиденциальности",
        ["Home/Error"] = "Страница ошибки",
        ["Dispatch/Index"] = "Диспетчерская",
        ["Dispatch/Assign"] = "Назначение курьера",
        ["Dispatch/Move"] = "Перенос заказа",
        ["Import/Index"] = "Импорт Excel",
        ["Import/Upload"] = "Загрузка и импорт Excel",
        ["Import/Details"] = "Отчёт об импорте",
        ["Access/Index"] = "Управление доступом по IP",
        ["Access/Add"] = "Добавление IP-адреса",
        ["Access/Update"] = "Изменение роли или TTL",
        ["Access/Delete"] = "Удаление IP-адреса",
        ["MyOrders/Index"] = "Мои заказы",
        ["Audit/Index"] = "Аудит-журнал",
    };

    public static string Describe(string? controller, string? action)
    {
        if (string.IsNullOrWhiteSpace(controller) || string.IsNullOrWhiteSpace(action))
        {
            return UnknownRoute;
        }

        var key = $"{controller.Trim()}/{action.Trim()}";
        return Titles.TryGetValue(key, out var title) ? title : key;
    }
}
