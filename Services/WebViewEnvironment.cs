using Microsoft.Web.WebView2.Core;
using QuickPanel.Models;
using System.IO;

namespace QuickPanel.Services;

/// <summary>
/// Provee un único CoreWebView2Environment compartido por toda la app.
///
/// Antes cada panel creaba su propio environment con un UserDataFolder distinto,
/// lo que multiplicaba los procesos base de Chromium (GPU, red, storage, audio…)
/// por cada app abierta. Compartiendo un solo environment + UserDataFolder, esos
/// procesos base se comparten entre todos los paneles; el aislamiento de sesión
/// (cookies, login) se mantiene usando un CoreWebView2Profile nombrado por app.
/// </summary>
public static class WebViewEnvironment
{
    private static volatile CoreWebView2Environment? _env;
    private static readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Descarta el environment compartido SOLO si sigue siendo <paramref name="failed"/>
    /// (cuyo proceso de navegador murió), para que el próximo panel cree uno nuevo.
    /// Es condicional porque varios paneles reciben BrowserProcessExited a la vez: un Reset
    /// tardío no debe tirar un environment nuevo ya creado por un panel reabierto.
    /// Es async a propósito: GetAsync retiene _gate mientras espera CreateAsync, cuya
    /// continuación necesita el hilo de UI; un Wait() síncrono acá sería un deadlock.
    /// </summary>
    public static async Task ResetAsync(CoreWebView2Environment failed)
    {
        await _gate.WaitAsync();
        try { if (ReferenceEquals(_env, failed)) _env = null; }
        finally { _gate.Release(); }
    }

    /// <summary>Carpeta de datos compartida para todos los perfiles.</summary>
    public static string SharedUserDataFolder =>
        Path.Combine(SettingsService.ProfilesDir, "Shared");

    /// <summary>Argumentos de Chromium con los que se creó el environment actual
    /// (null si aún no se creó). Sirve para saber si un cambio de ajustes requiere reiniciar.</summary>
    public static string? EffectiveArguments { get; private set; }

    /// <summary>
    /// Valida y normaliza el servidor proxy: <c>[esquema://]host:puerto</c>, con esquema
    /// opcional http/https/socks4/socks5. Seguridad: el valor termina en la línea de comandos
    /// de Chromium, así que la validación estricta evita inyectar flags (espacios, comillas, etc.).
    /// </summary>
    public static bool TryNormalizeProxyServer(string? input, out string normalized)
    {
        normalized = "";
        var s = input?.Trim();
        if (string.IsNullOrEmpty(s)) return false;

        string scheme = "";
        int sep = s.IndexOf("://", StringComparison.Ordinal);
        if (sep >= 0)
        {
            scheme = s[..sep].ToLowerInvariant();
            if (scheme is not ("http" or "https" or "socks4" or "socks5")) return false;
            s = s[(sep + 3)..];
        }

        string host, portText;
        if (s.StartsWith('['))
        {
            // IPv6 entre corchetes: [..]:puerto
            int close = s.IndexOf(']');
            if (close < 0 || close + 1 >= s.Length || s[close + 1] != ':') return false;
            var inner = s[1..close];
            // IPAddress.TryParse tolera basura tras '%' (zona): rechazar zonas por completo.
            if (inner.Contains('%')) return false;
            if (!System.Net.IPAddress.TryParse(inner, out var ip)
                || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6
                || ip.ScopeId != 0) return false;
            // Se arma desde la IP parseada, nunca desde el texto crudo.
            host = "[" + ip.ToString() + "]";
            portText = s[(close + 2)..];
        }
        else
        {
            int colon = s.LastIndexOf(':');
            if (colon <= 0) return false;
            host = s[..colon];
            portText = s[(colon + 1)..];
            if (!IsValidDnsOrIpv4(host)) return false;
            host = host.ToLowerInvariant();
        }

        if (portText.Length == 0 || portText.Length > 5 || !portText.All(char.IsAsciiDigit)) return false;
        if (!int.TryParse(portText, out int port) || port < 1 || port > 65535) return false;

        normalized = (scheme.Length > 0 ? scheme + "://" : "") + host + ":" + port;
        return true;
    }

    /// <summary>Nombre DNS (etiquetas de 1-63 chars de letras, dígitos y '-', sin '-' al borde)
    /// o IPv4 (si todas las etiquetas son numéricas debe ser una IPv4 válida de 4 octetos).</summary>
    private static bool IsValidDnsOrIpv4(string host)
    {
        if (host.Length == 0 || host.Length > 253) return false;
        var labels = host.Split('.');
        bool allNumeric = true;
        foreach (var label in labels)
        {
            if (label.Length == 0 || label.Length > 63) return false;
            // "0x..." lo interpreta Chromium como IPv4 hexadecimal aunque pase por DNS: se rechaza.
            if (label.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return false;
            if (label[0] == '-' || label[^1] == '-') return false;
            foreach (var c in label)
                if (!(char.IsAsciiLetterOrDigit(c) || c == '-')) return false;
            if (!label.All(char.IsAsciiDigit)) allNumeric = false;
        }
        if (allNumeric)
        {
            if (labels.Length != 4) return false;
            foreach (var l in labels)
                // Cero a la izquierda: .NET/Chromium lo toman como octal (010 → 8), se rechaza.
                if (l.Length > 3 || (l.Length > 1 && l[0] == '0') || int.Parse(l) > 255) return false;
            if (!System.Net.IPAddress.TryParse(host, out var ip4)
                || ip4.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        }
        return true;
    }

    /// <summary>
    /// Valida y normaliza la lista de excepciones del proxy (separadas por ';' o ',').
    /// Vacía es válida. Caracteres permitidos: ver el patrón; excluye espacios y comillas.
    /// </summary>
    public static bool TryNormalizeProxyBypass(string? input, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(input)) return true;
        if (input.Length > 2048) return false;

        var parts = new List<string>();
        foreach (var raw in input.Split(';', ','))
        {
            var e = raw.Trim();
            if (e.Length == 0) continue;
            if (!System.Text.RegularExpressions.Regex.IsMatch(e, @"^[A-Za-z0-9.*\-_:\[\]<>/]+\z")) return false;
            parts.Add(e);
            if (parts.Count > 100) return false;
        }
        normalized = string.Join(';', parts);
        return true;
    }

    /// <summary>
    /// ÚNICO lugar donde se arman los AdditionalBrowserArguments del environment.
    /// Los flags futuros se agregan acá.
    /// </summary>
    public static string BuildArguments()
    {
        var list = new List<string>();
        var s = SettingsService.Current;

        if (s.ProxyMode == ProxyMode.Manual && !string.IsNullOrWhiteSpace(s.ProxyServer))
        {
            // Segunda defensa (además de la normalización): el valor va a la línea de comandos,
            // así que solo se agrega si matchea una lista blanca estricta de caracteres.
            if (TryNormalizeProxyServer(s.ProxyServer, out var server)
                && System.Text.RegularExpressions.Regex.IsMatch(server, @"^[a-z0-9.:\[\]\-/]+\z"))
            {
                list.Add($"--proxy-server=\"{server}\"");
                if (TryNormalizeProxyBypass(s.ProxyBypass, out var bypass) && bypass.Length > 0)
                {
                    if (System.Text.RegularExpressions.Regex.IsMatch(bypass, @"^[A-Za-z0-9.*\-_:\[\]<>/;]+\z"))
                        list.Add($"--proxy-bypass-list=\"{bypass}\"");
                    else if (DebugLog.Enabled)
                        DebugLog.Write("Proxy bypass ignorado: caracteres no permitidos");
                }
            }
            else if (DebugLog.Enabled)
            {
                DebugLog.Write("Proxy manual ignorado: servidor inválido");
            }
        }

        return string.Join(' ', list);
    }

    // TODO: autenticación de proxy (CoreWebView2.BasicAuthenticationRequested) no implementada;
    // iría en el alta de cada CoreWebView2 (AppHostWindow.InitWebViewAsync) o como helper acá.

    /// <summary>Obtiene (o crea una sola vez) el environment compartido.</summary>
    public static async Task<CoreWebView2Environment> GetAsync()
    {
        var existing = _env; // una sola lectura: ResetAsync puede poner null en cualquier momento
        if (existing != null) return existing;
        await _gate.WaitAsync();
        try
        {
            if (_env == null)
            {
                Directory.CreateDirectory(SharedUserDataFolder);
                var args = BuildArguments();
                var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = args };
                _env = await CoreWebView2Environment.CreateAsync(null, SharedUserDataFolder, options);
                // Si el navegador muere sin paneles abiertos nadie llama a ResetAsync (lo hace
                // AppHostWindow.OnProcessFailed): descartar el entorno acá. Solo ante falla; una salida
                // normal (sin controles) no lo invalida y resetear tiraría el precalentado.
                var created = _env;
                created.BrowserProcessExited += (_, e) =>
                {
                    if (e.BrowserProcessExitKind == CoreWebView2BrowserProcessExitKind.Failed)
                        _ = ResetAsync(created);
                };
                EffectiveArguments = args;
                if (DebugLog.Enabled) DebugLog.Write($"WebView2 args: '{args}'");
            }
            return _env!;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Espera a que salga el proceso de navegador de WebView2 (o a que venza el timeout).
    /// Hay que llamarlo ANTES de cerrar los paneles: la suscripción se hace de forma
    /// síncrona acá, así no se pierde el evento si el cierre es rápido.
    /// </summary>
    public static Task WaitForBrowserExitAsync(TimeSpan timeout)
    {
        var env = _env;
        if (env == null) return Task.CompletedTask;

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<CoreWebView2BrowserProcessExitedEventArgs> handler = (_, _) => tcs.TrySetResult();
        env.BrowserProcessExited += handler;

        return WaitAsync();

        async Task WaitAsync()
        {
            try { await Task.WhenAny(tcs.Task, Task.Delay(timeout)); }
            finally { try { env.BrowserProcessExited -= handler; } catch { } }
        }
    }

    /// <summary>Nombre de perfil válido para una app. Los perfiles permiten letras,
    /// dígitos, guión bajo, guión y punto; máx. 64 chars.</summary>
    public static string ProfileNameFor(string appId)
    {
        var clean = new string(appId.Where(c =>
            char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.').ToArray());
        if (clean.Length == 0) clean = "app";
        return clean.Length > 64 ? clean[..64] : clean;
    }
}
