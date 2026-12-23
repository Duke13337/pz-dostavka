using System.Globalization;
using ClosedXML.Excel;

namespace Delivery.Core.Import;

/// <summary>
/// Типизированное чтение ячеек Excel: даты, время и числа в файлах варианта могут быть
/// как текстом («2026-12-22», «09:00», «2,4»), так и «родными» значениями Excel.
/// </summary>
internal static class ExcelCellReader
{
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy", "yyyy.MM.dd"];
    private static readonly string[] TimeFormats = ["HH:mm", "H:mm", "HH:mm:ss", "H:mm:ss"];

    public static string ReadText(IXLCell cell)
    {
        if (cell.IsEmpty()) return string.Empty;

        return cell.DataType switch
        {
            XLDataType.Text => cell.GetString().Trim(),
            XLDataType.Number => cell.GetDouble().ToString(CultureInfo.InvariantCulture),
            XLDataType.Boolean => cell.GetBoolean() ? "ИСТИНА" : "ЛОЖЬ",
            XLDataType.DateTime => cell.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            XLDataType.TimeSpan => cell.GetTimeSpan().ToString(),
            _ => cell.Value.ToString().Trim(),
        };
    }

    public static bool TryReadDecimal(IXLCell cell, out decimal value)
    {
        value = 0m;
        if (cell.IsEmpty()) return false;

        switch (cell.DataType)
        {
            case XLDataType.Number:
                value = Convert.ToDecimal(cell.GetDouble(), CultureInfo.InvariantCulture);
                return true;

            case XLDataType.Text:
                var text = cell.GetString().Trim().Replace('\u00A0', ' ').Replace(" ", string.Empty);
                if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)) return true;
                if (text.Contains(',') &&
                    decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value)) return true;
                return false;

            default:
                return false;
        }
    }

    public static bool TryReadInt(IXLCell cell, out int value)
    {
        value = 0;
        if (!TryReadDecimal(cell, out var number)) return false;
        if (number != decimal.Truncate(number) || number < int.MinValue || number > int.MaxValue) return false;

        value = (int)number;
        return true;
    }

    public static bool TryReadDate(IXLCell cell, out DateOnly value)
    {
        value = default;
        if (cell.IsEmpty()) return false;

        switch (cell.DataType)
        {
            case XLDataType.DateTime:
                value = DateOnly.FromDateTime(cell.GetDateTime());
                return true;

            case XLDataType.Number:
                try
                {
                    value = DateOnly.FromDateTime(DateTime.FromOADate(cell.GetDouble()));
                    return true;
                }
                catch (ArgumentException)
                {
                    return false;
                }

            case XLDataType.Text:
                return DateOnly.TryParseExact(cell.GetString().Trim(), DateFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out value);

            default:
                return false;
        }
    }

    public static bool TryReadTime(IXLCell cell, out TimeOnly value)
    {
        value = default;
        if (cell.IsEmpty()) return false;

        switch (cell.DataType)
        {
            case XLDataType.DateTime:
                value = TimeOnly.FromDateTime(cell.GetDateTime());
                return true;

            case XLDataType.TimeSpan:
                var span = cell.GetTimeSpan();
                if (span < TimeSpan.Zero || span >= TimeSpan.FromDays(1)) return false;
                value = TimeOnly.FromTimeSpan(span);
                return true;

            case XLDataType.Number:
                var days = cell.GetDouble();
                if (days < 0 || days >= 1) return false;
                value = TimeOnly.FromTimeSpan(TimeSpan.FromDays(days));
                return true;

            case XLDataType.Text:
                var text = cell.GetString().Trim();
                if (TimeOnly.TryParseExact(text, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None,
                        out value)) return true;
                if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime))
                {
                    value = TimeOnly.FromDateTime(dateTime);
                    return true;
                }
                return false;

            default:
                return false;
        }
    }
}
