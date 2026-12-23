using System.Globalization;
using System.Net;
using System.Net.Sockets;
using ClosedXML.Excel;
using Delivery.Core.Entities;

namespace Delivery.Core.Import;

public sealed partial class ExcelImportParser
{
    private static readonly Dictionary<string, IpRole> IpRoleMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["администратор"] = IpRole.Admin,
        ["клиент"] = IpRole.Client,
        ["запрещен"] = IpRole.Denied,
    };

    private static SheetOutcome<IpAccessEntry> ParseIpEntries(IXLWorksheet ws, DateTimeOffset now)
    {
        var outcome = new SheetOutcome<IpAccessEntry>();
        var layout = LocateTable(ws, "IP-адрес");
        var ipCol = FindColumn(layout, ws.Name, "IP-адрес");
        var roleCol = FindColumn(layout, ws.Name, "Роль");
        var deviceCol = FindColumn(layout, ws.Name, "Устройство");
        var commentCol = FindColumn(layout, ws.Name, "Комментарий");
        var ttlCol = FindColumn(layout, ws.Name, "TTL");
        int[] mapped = [ipCol, roleCol, deviceCol, commentCol, ttlCol];

        var lastRow = ws.LastRowUsed()?.RowNumber() ?? layout.HeaderRow;
        var seenIps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var rowNumber = layout.HeaderRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var ipText = ExcelCellReader.ReadText(ws.Cell(rowNumber, ipCol));
            if (!IsDataRow(ws, rowNumber, mapped, ipText, idPrefix: null)) continue;

            outcome.TotalRows++;
            var issues = new List<ImportIssue>();
            var entityId = ipText.Length > 0 ? ipText : null;

            // 1. Формат IPv4 и уникальность в списке.
            var ipOk = TryParseIpv4(ipText, out var canonicalIp);
            if (ipText.Length == 0)
            {
                issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «IP-адрес»."));
            }
            else if (!ipOk)
            {
                issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.InvalidIp,
                    $"Некорректный IPv4-адрес «{ipText}»."));
            }
            else if (seenIps.TryGetValue(canonicalIp, out var firstRow))
            {
                issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.DuplicateIp,
                    $"IP-адрес «{canonicalIp}» уже встречается в листе (строка {firstRow})."));
            }
            else
            {
                seenIps[canonicalIp] = rowNumber;
            }

            // 2. Роль из белого списка.
            var roleText = ExcelCellReader.ReadText(ws.Cell(rowNumber, roleCol));
            IpRole role = default;
            var roleOk = roleText.Length > 0 && IpRoleMap.TryGetValue(Normalize(roleText), out role);
            if (roleText.Length == 0)
            {
                issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.RequiredField,
                    "Не заполнено обязательное поле «Роль»."));
            }
            else if (!roleOk)
            {
                issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.IpRoleInvalid,
                    $"Недопустимая роль «{roleText}». Допустимые значения: Администратор, Клиент, Запрещён."));
            }

            // 3. TTL: целое число часов больше 0 либо «—» (бессрочно).
            var ttlText = ExcelCellReader.ReadText(ws.Cell(rowNumber, ttlCol));
            int? ttl = null;
            if (!IsEmptyTtl(ttlText))
            {
                if (ExcelCellReader.TryReadInt(ws.Cell(rowNumber, ttlCol), out var ttlValue) && ttlValue > 0)
                {
                    ttl = ttlValue;
                }
                else
                {
                    issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.IpTtlInvalid,
                        "TTL должен быть целым числом часов больше 0 или «—» (бессрочно)."));
                }
            }

            // 4. Необязательные текстовые поля.
            var device = ExcelCellReader.ReadText(ws.Cell(rowNumber, deviceCol));
            if (device.Length > 200)
            {
                issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.FieldTooLong,
                    "Поле «Устройство» длиннее 200 символов."));
            }

            var comment = ExcelCellReader.ReadText(ws.Cell(rowNumber, commentCol));
            if (comment.Length > 500)
            {
                issues.Add(Issue(ws.Name, rowNumber, entityId, ImportIssueSeverity.Error, ImportIssueCodes.FieldTooLong,
                    "Поле «Комментарий» длиннее 500 символов."));
            }

            if (issues.Count > 0)
            {
                outcome.Issues.AddRange(issues);
                continue;
            }

            outcome.Items.Add(new IpAccessEntry
            {
                IpAddress = canonicalIp,
                Role = role,
                Device = NullIfEmpty(device),
                Comment = NullIfEmpty(comment),
                TtlHours = ttl,
                CreatedAt = now,
                ExpiresAt = ttl.HasValue ? now.AddHours(ttl.Value) : null,
                LastSeenAt = null,
            });
        }

        return outcome;
    }

    private static bool IsEmptyTtl(string text) =>
        text.Length == 0 || text is "—" or "–" or "-" or "−";

    /// <summary>Строгий IPv4: четыре октета 0–255 без ведущих нулей, только каноническая запись.</summary>
    private static bool TryParseIpv4(string text, out string canonical)
    {
        canonical = string.Empty;
        var parts = text.Split('.');
        if (parts.Length != 4) return false;

        foreach (var part in parts)
        {
            if (part.Length is 0 or > 3) return false;
            if (part.Length > 1 && part[0] == '0') return false;
            foreach (var ch in part)
            {
                if (!char.IsAsciiDigit(ch)) return false;
            }

            if (!byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return false;
        }

        if (!IPAddress.TryParse(text, out var address) || address.AddressFamily != AddressFamily.InterNetwork) return false;

        canonical = address.ToString();
        return string.Equals(canonical, text, StringComparison.Ordinal);
    }
}
