namespace Delivery.Web.Security;

/// <summary>Служебные статические файлы: не требуют IP-доступа и не засоряют аудит-журнал.</summary>
public static class StaticAssetPaths
{
    private static readonly string[] Prefixes =
    [
        "/css/",
        "/js/",
        "/lib/",
        "/_framework/",
        "/_vs/",
        "/favicon.ico",
        "/Delivery.Web.styles.css",
    ];

    public static bool IsStaticAsset(PathString path)
    {
        var value = path.Value;
        if (string.IsNullOrEmpty(value)) return false;

        return Prefixes.Any(prefix => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
