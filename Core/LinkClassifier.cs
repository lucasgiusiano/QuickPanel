using System.Net;
using System.Text.RegularExpressions;

namespace QuickPanel.Core;

/// <summary>
/// Clasifica URLs como internas (quedan en el panel) o externas (van al navegador).
/// Clase pura: sin WPF ni WebView2.
/// </summary>
internal static class LinkClassifier
{
    // Proveedores de login federado. Facebook se trata aparte porque el dominio entero
    // es una red social: solo sus rutas de login cuentan como auth.
    private static readonly string[] AuthHosts =
    {
        "accounts.google.com", "login.microsoftonline.com", "login.live.com",
        "appleid.apple.com", "auth0.com", "okta.com", "duosecurity.com"
    };

    // Segundos niveles frecuentes bajo un ccTLD (banco.com.uy, bbc.co.uk...). Heurístico.
    private static readonly HashSet<string> SecondLevel = new(StringComparer.Ordinal)
    {
        "com", "net", "org", "gov", "gob", "edu", "ac", "co", "mil", "nom", "ne", "or", "go", "info", "biz", "int"
    };

    private static readonly Regex FacebookOAuthVersioned =
        new(@"^/v\d+\.\d+/dialog/oauth", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Dominio registrable aproximado: últimas 2 etiquetas, o 3 en ccTLD con segundo nivel.</summary>
    public static string RegistrableDomain(string host)
    {
        host = (host ?? "").ToLowerInvariant().TrimEnd('.');
        if (IPAddress.TryParse(host, out _) || !host.Contains('.')) return host;

        var parts = host.Split('.');
        if (parts.Length >= 3 && parts[^1].Length == 2 && SecondLevel.Contains(parts[^2]))
            return string.Join('.', parts[^3], parts[^2], parts[^1]);
        return parts.Length <= 2 ? host : string.Join('.', parts[^2], parts[^1]);
    }

    /// <summary>True si la URL es de un proveedor de login federado (Google, Microsoft, Facebook login…).</summary>
    public static bool IsAuthUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var host = uri.Host;

        if (AuthHosts.Any(a => host.Equals(a, StringComparison.OrdinalIgnoreCase)
                            || host.EndsWith("." + a, StringComparison.OrdinalIgnoreCase)))
            return true;

        if (host.Equals("facebook.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".facebook.com", StringComparison.OrdinalIgnoreCase))
        {
            var path = uri.AbsolutePath;
            return path.Equals("/login", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/login/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/login.php", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/dialog/oauth", StringComparison.OrdinalIgnoreCase)
                // 2FA y verificaciones de Facebook: deben seguir en el panel.
                || path.StartsWith("/checkpoint", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/two_step_verification", StringComparison.OrdinalIgnoreCase)
                || FacebookOAuthVersioned.IsMatch(path);
        }
        return false;
    }

    /// <summary>True si la URL debe quedar en el panel: mismo dominio base que la app o un login.</summary>
    public static bool IsInternal(string url, string appUrl)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return false;
        if (IsAuthUrl(url)) return true;
        // IdnHost (punycode) porque WebView2 entrega hosts en punycode y la app puede estar guardada en Unicode.
        // Ante la duda (URL de la app inválida), no sacar del panel.
        if (!Uri.TryCreate(appUrl, UriKind.Absolute, out var app)) return true;
        return string.Equals(RegistrableDomain(uri.IdnHost), RegistrableDomain(app.IdnHost),
            StringComparison.OrdinalIgnoreCase);
    }
}
