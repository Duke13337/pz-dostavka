using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Delivery.Core.Security;

/// <summary>Нормализация IP-адресов и строгая проверка IPv4 для белого списка.</summary>
public static class IpAddressHelper
{
    /// <summary>Канонический IP для localhost (IPv6 ::1 и IPv4 127.0.0.1 сводятся к одному значению).</summary>
    public const string LoopbackIpv4 = "127.0.0.1";

    /// <summary>Строгий IPv4: четыре октета 0–255 без ведущих нулей, только каноническая запись.</summary>
    public static bool TryParseIpv4(string? text, out string canonical)
    {
        canonical = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;

        text = text.Trim();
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

    /// <summary>
    /// Приводит адрес соединения к канонической строке: IPv4-mapped IPv6 → IPv4,
    /// ::1 и 127.0.0.1 → «127.0.0.1», остальные адреса — как есть.
    /// </summary>
    public static string? Normalize(IPAddress? address)
    {
        if (address is null) return null;

        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.Equals(IPAddress.Loopback) || address.Equals(IPAddress.IPv6Loopback)) return LoopbackIpv4;

        return address.ToString();
    }

    public static string? Normalize(string? ipAddress) =>
        IPAddress.TryParse(ipAddress, out var parsed) ? Normalize(parsed) : null;

    public static bool IsLocalhost(string? normalizedIp) =>
        string.Equals(normalizedIp, LoopbackIpv4, StringComparison.Ordinal);
}
