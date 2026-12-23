using ClosedXML.Excel;

namespace Delivery.Tests.Import;

/// <summary>Сборка синтетических книг Excel с той же структурой листов, что и файл варианта 3.</summary>
internal static class TestWorkbooks
{
    public const int HeaderRowNumber = 4;

    public static MemoryStream Build(
        IEnumerable<object?[]>? slots = null,
        IEnumerable<object?[]>? couriers = null,
        IEnumerable<object?[]>? orders = null,
        IEnumerable<object?[]>? ipEntries = null,
        bool includeSlots = true,
        bool includeCouriers = true,
        bool includeOrders = true,
        bool includeIp = true,
        Action<XLWorkbook>? customize = null)
    {
        using var workbook = new XLWorkbook();

        if (includeOrders)
        {
            AddSheet(workbook, "Заказы", "Вариант 3 · Доставка — заказы",
                ["ID", "Клиент", "Адрес", "Зона", "Слот (ID)", "Курьер (ID)", "Вес, кг", "Сумма, ₽", "Статус"],
                orders ?? []);
        }

        if (includeCouriers)
        {
            AddSheet(workbook, "Курьеры", "Вариант 3 · Доставка — курьеры",
                ["ID", "ФИО", "Телефон", "Транспорт", "Зона", "Вместимость, заказов"],
                couriers ?? []);
        }

        if (includeSlots)
        {
            AddSheet(workbook, "Слоты", "Вариант 3 · Доставка — интервалы доставки",
                ["ID", "Дата", "Начало", "Конец", "Зона", "Вместимость"],
                slots ?? []);
        }

        if (includeIp)
        {
            AddSheet(workbook, "IP-доступ", "Вариант 3 · Доступ по IP",
                ["IP-адрес", "Роль", "Устройство", "Комментарий", "TTL (часов)"],
                ipEntries ?? []);
        }

        var rules = workbook.Worksheets.Add("Валидация импорта");
        rules.Cell(2, 2).SetValue("Вариант 3 · Правила валидации импорта");
        rules.Cell(4, 2).SetValue("Поле");
        rules.Cell(4, 3).SetValue("Правило");
        rules.Cell(4, 4).SetValue("Действие при ошибке");

        customize?.Invoke(workbook);

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static void AddSheet(XLWorkbook workbook, string name, string title, string[] headers, IEnumerable<object?[]> rows)
    {
        var ws = workbook.Worksheets.Add(name);
        ws.Cell(2, 2).SetValue(title);
        for (var i = 0; i < headers.Length; i++)
        {
            ws.Cell(HeaderRowNumber, i + 2).SetValue(headers[i]);
        }

        var rowNumber = HeaderRowNumber + 1;
        foreach (var row in rows)
        {
            for (var i = 0; i < row.Length; i++)
            {
                var value = row[i];
                var cell = ws.Cell(rowNumber, i + 2);
                switch (value)
                {
                    case null:
                        break;
                    case string text:
                        cell.SetValue(text);
                        break;
                    case int number:
                        cell.SetValue(number);
                        break;
                    case long number:
                        cell.SetValue(number);
                        break;
                    case double number:
                        cell.SetValue(number);
                        break;
                    case decimal number:
                        cell.SetValue((double)number);
                        break;
                    case DateTime dateTime:
                        cell.SetValue(dateTime);
                        break;
                    case TimeSpan timeSpan:
                        cell.SetValue(timeSpan);
                        break;
                    default:
                        cell.SetValue(value.ToString() ?? string.Empty);
                        break;
                }
            }

            rowNumber++;
        }
    }
}
