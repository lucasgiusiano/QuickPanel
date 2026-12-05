using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using QuickPanel.Models;

namespace QuickPanel.Services;

/// <summary>
/// Caché de favicons de apps, en memoria y en disco.
///
/// Antes cada apertura del menú creaba un BitmapImage nuevo con UriSource remoto,
/// disparando una descarga HTTP por ícono cada vez. Eso causaba el retraso visible
/// en el primer despliegue. Aquí se cachea el BitmapImage ya cargado por clave
/// (URL de favicon o ruta de ícono custom); las siguientes aperturas son instantáneas.
///
/// El caché en memoria se respalda en disco (<c>%AppData%\QuickPanel\IconCache</c>),
/// así que la descarga remota ocurre UNA vez en la vida de la app y no en cada arranque.
///
/// La clave (<see cref="AppEntry.FaviconFor"/>) es el favicon.ico del host EXACTO de la
/// app, sin generalizar a dominio raíz: generalizar rompe apps cuyo ícono vive en el
/// subdominio (mail.google.com no es el logo de Google, es el de Gmail). Si esa URL no
/// responde, <see cref="FaviconSources"/> prueba otras fuentes en orden antes de
/// resignarse a la inicial del nombre en el círculo.
///
/// Excepción controlada (D-019): si el host no tiene favicon.ico propio (404 o no-imagen),
/// el panel ofrece la URL de ícono que declara la página (<see cref="OfferPageIcon"/>) y
/// se descarga el archivo ORIGINAL por HTTP (<see cref="Adopt"/>), nunca el ícono reducido
/// que entrega WebView2. Si el host sí tiene favicon.ico propio, ese manda.
/// </summary>
public static class IconCache
{
    private static readonly Dictionary<string, BitmapImage> _cache = new();
    private static readonly HashSet<string> _retrying = new();
    // Caché negativa: clave -> instante hasta el cual no se reintenta la descarga. Protegida por _lock.
    private static readonly Dictionary<string, DateTime> _failedUntil = new();
    // Ícono de página: claves ya resueltas (host con ícono propio o ya adoptado) e intentos "key|url" ya hechos. Protegidas por _lock.
    private static readonly HashSet<string> _pageIconResolved = new();
    private static readonly HashSet<string> _pageIconTried = new(); // "key|url"
    private static readonly object _lock = new();
    private static bool _preloaded;

    /// <summary>Reintentos por fuente ante errores transitorios de red.</summary>
    private const int MaxAttemptsPerSource = 2;

    /// <summary>
    /// Se dispara con la clave del ícono cuando termina de descargarse en segundo plano
    /// (Get nunca descarga en el hilo del llamador). Permite que un dock/panel ya abierto
    /// reemplace la inicial de respaldo sin esperar a la próxima apertura. Puede llegar
    /// en cualquier hilo: quien se suscriba debe marshalear al de UI.
    /// </summary>
    public static event Action<string>? IconUpdated;

    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "QuickPanel", "IconCache");

    private const string CacheExt = ".ico";

    /// <summary>Devuelve la clave de ícono de una app (ruta custom o URL de favicon).</summary>
    public static string KeyFor(AppEntry app) =>
        app.HasCustomIcon ? app.IconPath : AppEntry.FaviconFor(app.Url);

    /// <summary>Obtiene el BitmapImage cacheado para una clave. NUNCA toca la red: para
    /// claves http devuelve lo que haya en memoria/disco y, si no hay nada, devuelve null
    /// y lanza la descarga en segundo plano (al terminar se dispara <see cref="IconUpdated"/>).
    /// Las rutas locales (ícono custom) se leen de forma sincrónica. Devuelve null si la
    /// clave es vacía o la carga falla.</summary>
    public static BitmapImage? Get(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;

        var cached = TryGetCached(key);
        if (cached != null) return cached;

        if (IsHttp(key))
        {
            // La UI no debe esperar a la red: descarga en segundo plano, mientras tanto
            // quien llama muestra la inicial de respaldo.
            RetryInBackground(key);
            return null;
        }

        // Ruta local: lectura de disco rápida, se mantiene sincrónica.
        // Caché negativa también para íconos custom locales, así un archivo inválido no se relee
        // y decodifica en cada rebuild del dock (mismo plazo que los remotos).
        lock (_lock)
        {
            if (_failedUntil.TryGetValue(key, out var until) && DateTime.UtcNow < until) return null;
        }
        var img = Load(key, out var bytes);
        if (img != null)
        {
            StoreRemote(key, img, bytes);
            lock (_lock) { _failedUntil.Remove(key); }
        }
        else
        {
            lock (_lock) { _failedUntil[key] = DateTime.UtcNow.AddMinutes(5); }
        }
        return img;
    }

    /// <summary>Busca la clave en memoria y luego en el caché de disco, SIN tocar la red.
    /// Para llamar desde el hilo de UI cuando no se quiere arriesgar un bloqueo.</summary>
    public static BitmapImage? TryGetCached(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;

        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached)) return cached;
        }

        var bytes = ReadFromDisk(key);
        if (bytes == null) return null;

        var img = DecodeFrozen(bytes);
        if (img == null) return null;

        lock (_lock)
        {
            // No pisar un ícono recién adoptado con el viejo del disco.
            if (!_cache.TryAdd(key, img)) img = _cache[key];
        }
        return img;
    }

    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Guarda en memoria y disco un ícono descargado.</summary>
    private static void StoreRemote(string key, BitmapImage img, byte[]? bytes)
    {
        lock (_lock) { _cache[key] = img; }
        if (bytes is { Length: > 0 }) WriteToDisk(key, bytes);
    }

    /// <summary>Lanza (una sola vez por clave) un reintento en segundo plano con la
    /// cadena completa de fuentes y reintentos. No bloquea al llamador.</summary>
    private static void RetryInBackground(string key)
    {
        lock (_lock)
        {
            if (_cache.ContainsKey(key)) return;
            // Caché negativa: si falló hace poco, no volver a golpear la red en cada Get.
            if (_failedUntil.TryGetValue(key, out var until) && DateTime.UtcNow < until) return;
            if (!_retrying.Add(key)) return; // ya hay un reintento en curso para esta clave
        }

        Task.Run(() =>
        {
            try
            {
                var img = Load(key, out var bytes);
                if (img != null)
                {
                    StoreRemote(key, img, bytes);
                    lock (_lock) { _failedUntil.Remove(key); }
                    IconUpdated?.Invoke(key); // el panel ya podría estar mostrando la inicial de respaldo
                }
                else
                {
                    lock (_lock) { _failedUntil[key] = DateTime.UtcNow.AddMinutes(5); }
                }
            }
            finally
            {
                // En finally para que una excepción no deje la clave trabada como "en curso".
                lock (_lock) { _retrying.Remove(key); }
            }
        });
    }

    /// <summary>Descarga <paramref name="iconUrl"/> en segundo plano y la guarda como ícono
    /// de <paramref name="key"/>, reemplazando lo que hubiera (memoria y disco). Solo
    /// http/https; si lo descargado no decodifica (ej. SVG) se descarta. No bloquea.</summary>
    public static void Adopt(string key, string iconUrl) =>
        Task.Run(() => { try { AdoptCore(key, iconUrl); } catch { } });

    /// <summary>Versión bloqueante de <see cref="Adopt"/>: SOLO desde Task.Run. Devuelve
    /// true si el ícono se guardó. Si hay otra descarga en curso para la clave espera su
    /// turno (máx. ~120 s) en vez de descartar el pedido.</summary>
    private static bool AdoptCore(string key, string iconUrl)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(iconUrl) || !IsHttp(iconUrl)) return false;

        bool added = false;
        for (int i = 0; i < 600 && !added; i++)
        {
            lock (_lock) { added = _retrying.Add(key); }
            if (!added) Thread.Sleep(200);
        }
        if (!added)
        {
            if (DebugLog.Enabled) DebugLog.Write($"[perf] adopt {iconUrl} abandonado: clave {key} ocupada");
            return false;
        }

        try
        {
            // Clave == URL (presets): si otro hilo ya la dejó en caché mientras esperábamos, listo.
            if (string.Equals(key, iconUrl, StringComparison.OrdinalIgnoreCase))
            {
                lock (_lock) { if (_cache.ContainsKey(key)) return true; }
            }

            for (int attempt = 1; attempt <= MaxAttemptsPerSource; attempt++)
            {
                try
                {
                    var bytes = _http.GetByteArrayAsync(iconUrl).GetAwaiter().GetResult();
                    var img = bytes is { Length: > 0 } ? DecodeFrozen(bytes) : null;
                    if (img == null)
                    {
                        if (DebugLog.Enabled) DebugLog.Write($"[perf] adopt {iconUrl} no es imagen decodificable");
                        return false; // contenido no válido: reintentar no cambia nada
                    }
                    StoreRemote(key, img, bytes);
                    lock (_lock) { _failedUntil.Remove(key); }
                    if (DebugLog.Enabled) DebugLog.Write($"[perf] adopt {iconUrl} -> {key} ok");
                    IconUpdated?.Invoke(key);
                    return true;
                }
                catch (Exception ex)
                {
                    if (DebugLog.Enabled) DebugLog.Write($"[perf] adopt {iconUrl} intento {attempt} error {ex.GetType().Name}");
                    if (attempt < MaxAttemptsPerSource) Thread.Sleep(200 * attempt);
                }
            }
            return false;
        }
        finally
        {
            lock (_lock) { _retrying.Remove(key); }
        }
    }

    /// <summary>Ofrece el ícono que declara la página para la app cuya clave es
    /// <paramref name="key"/>. Solo se adopta si una respuesta HTTP demuestra que el host NO
    /// tiene favicon.ico propio válido (no-imagen o error HTTP con código). Los fallos de red
    /// no adoptan y permiten reintentar en la próxima FaviconChanged. No bloquea.</summary>
    public static void OfferPageIcon(string key, string pageIconUrl)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(pageIconUrl)) return;
        if (!IsHttp(key) || !IsHttp(pageIconUrl)) return; // key no http = ícono custom
        // Es el favicon.ico por defecto que Chromium asume cuando la página no declara ninguno.
        if (string.Equals(pageIconUrl, key, StringComparison.OrdinalIgnoreCase)) return;

        var attemptId = key + "|" + pageIconUrl;
        lock (_lock)
        {
            if (_pageIconResolved.Contains(key) || !_pageIconTried.Add(attemptId)) return;
        }

        Task.Run(() =>
        {
            try
            {
                bool sinIcono;
                try
                {
                    var bytes = _http.GetByteArrayAsync(key).GetAwaiter().GetResult();
                    if (bytes is { Length: > 0 } && DecodeFrozen(bytes) != null)
                    {
                        lock (_lock) { _pageIconResolved.Add(key); }
                        if (DebugLog.Enabled) DebugLog.Write($"[perf] page-icon {pageIconUrl}: host {key} tiene ícono propio");
                        return;
                    }
                    sinIcono = true; // 200 con vacío o no-imagen
                }
                catch (HttpRequestException ex) when (ex.StatusCode is { } sc
                    && (int)sc >= 400 && (int)sc < 500 && (int)sc != 408 && (int)sc != 429)
                {
                    sinIcono = true; // 404, 403…: el host respondió que no hay ícono
                }
                catch (Exception ex)
                {
                    // Timeout, sin red, etc.: no se sabe nada; permitir reintentar luego.
                    lock (_lock) { _pageIconTried.Remove(attemptId); }
                    if (DebugLog.Enabled) DebugLog.Write($"[perf] page-icon {pageIconUrl}: sondeo de {key} falló ({ex.GetType().Name}), no se adopta");
                    return;
                }

                if (!sinIcono) return;
                if (DebugLog.Enabled) DebugLog.Write($"[perf] page-icon {pageIconUrl}: host {key} sin ícono, adoptando");
                bool ok = AdoptCore(key, pageIconUrl);
                if (ok) lock (_lock) { _pageIconResolved.Add(key); }
                if (DebugLog.Enabled) DebugLog.Write($"[perf] page-icon {pageIconUrl}: adopción {(ok ? "ok" : "fallida")}");
            }
            catch { /* optimización de ícono: nunca debe propagar */ }
        });
    }

    /// <param name="raw">Bytes crudos de la imagen, para poder respaldarla en disco.</param>
    private static BitmapImage? Load(string key, out byte[]? raw)
    {
        raw = null;
        try
        {
            byte[]? bytes;

            // Para URIs remotos (favicons), descargar los bytes de forma síncrona en
            // este hilo. Crear un BitmapImage con UriSource remoto descarga ASÍNCRONO
            // y la imagen no está lista al retornar (ni se puede Freeze), por eso antes
            // se cacheaban imágenes vacías. Cargando los bytes a un stream, la imagen
            // queda completa y congelable.
            if (IsHttp(key))
                bytes = DownloadWithFallback(key); // bloqueante: solo desde Task.Run
            else
                bytes = File.ReadAllBytes(key); // ruta de archivo local (ícono custom)

            if (bytes is not { Length: > 0 }) return null;

            var img = DecodeFrozen(bytes);
            if (img != null) raw = bytes;
            return img;
        }
        catch { return null; }
    }

    // ── Respaldo en disco ──

    /// <summary>Ruta del archivo de caché para una clave. La clave puede ser una URL o
    /// una ruta de archivo, así que se hashea para obtener un nombre válido y estable.</summary>
    private static string CachePath(string key)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(CacheDir, hash[..32] + CacheExt);
    }

    /// <summary>Lee el ícono respaldado en disco. Devuelve null si no hay respaldo o no
    /// se puede leer.</summary>
    private static byte[]? ReadFromDisk(string key)
    {
        try
        {
            var path = CachePath(key);
            if (!File.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            return bytes.Length > 0 ? bytes : null;
        }
        catch { return null; } // archivo bloqueado o corrupto
    }

    /// <summary>Respalda el ícono en disco. Escribe a un temporal y lo mueve, para que un
    /// lector concurrente nunca vea un archivo a medio escribir.</summary>
    private static void WriteToDisk(string key, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(CacheDir);

            var dest = CachePath(key);
            var tmp  = dest + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";

            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, dest, overwrite: true);
        }
        catch { /* el caché de disco es una optimización: si falla, se sigue con memoria */ }
    }

    /// <summary>Decodifica bytes a un BitmapImage congelado (usable desde cualquier hilo).
    /// Devuelve null si los bytes no son una imagen válida.</summary>
    private static BitmapImage? DecodeFrozen(byte[] bytes)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.StreamSource = new MemoryStream(bytes);
            img.CacheOption  = BitmapCacheOption.OnLoad; // copia el stream al decodificar
            img.EndInit();
            if (img.CanFreeze) img.Freeze();
            return img;
        }
        catch { return null; }
    }

    /// <summary>Recorre las fuentes de favicon en orden, reintentando cada una ante
    /// errores transitorios. Devuelve los bytes de la primera que responda, o null.
    /// Bloquea el hilo: SOLO llamar desde Task.Run, nunca desde el hilo de UI.</summary>
    private static byte[]? DownloadWithFallback(string primaryUrl)
    {
        foreach (var url in FaviconSources(primaryUrl))
        {
            for (int attempt = 1; attempt <= MaxAttemptsPerSource; attempt++)
            {
                long t0 = PerfLog.Now();
                try
                {
                    var bytes = _http.GetByteArrayAsync(url).GetAwaiter().GetResult();
                    if (DebugLog.Enabled)
                        DebugLog.Write($"[perf] favicon {url} intento {attempt} {System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F1} ms ok {bytes?.Length ?? 0} bytes");
                    if (bytes is { Length: > 0 })
                    {
                        // Solo se acepta si decodifica como imagen: un 200 con HTML (o un 404
                        // con cuerpo) no debe cortar la cadena. Sin reintento: el contenido
                        // no va a cambiar, se pasa a la siguiente fuente.
                        if (DecodeFrozen(bytes) != null) return bytes;
                        if (DebugLog.Enabled)
                            DebugLog.Write($"[perf] favicon {url} no es imagen, siguiente fuente");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    if (DebugLog.Enabled)
                        DebugLog.Write($"[perf] favicon {url} intento {attempt} {System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F1} ms error {ex.GetType().Name}");
                    if (attempt < MaxAttemptsPerSource)
                        Thread.Sleep(200 * attempt); // backoff corto antes de reintentar
                }
            }
            // esta fuente agotó sus reintentos → probar la siguiente
        }
        return null;
    }

    /// <summary>
    /// Fuentes de favicon a probar en orden, de más a menos específica:
    ///
    ///   1. favicon.ico del host EXACTO (la clave misma) — el que declara la propia app.
    ///      Es la fuente más confiable cuando existe: es el archivo real del sitio.
    ///   2. DuckDuckGo sobre el host exacto — conoce el ícono de sitios que no sirven
    ///      favicon.ico en la raíz (ej. subdominios de Google como gemini.google.com o
    ///      home.google.com). A diferencia de Google Favicons, responde 404 cuando no
    ///      tiene nada, así que no tapa un mejor resultado más adelante en la cadena.
    ///   3 y 4. Lo mismo, pero sobre el dominio raíz (sin subdominio): red de seguridad
    ///      para hosts cuyo ícono en realidad vive en el dominio padre.
    ///   5. Google s2favicons sobre el dominio raíz, al final: casi siempre devuelve algo
    ///      (200) aunque sea un ícono genérico — mejor eso que la inicial del nombre.
    /// </summary>
    private static IEnumerable<string> FaviconSources(string primaryUrl)
    {
        yield return primaryUrl;

        string host;
        try { host = new Uri(primaryUrl).Host; }
        catch { yield break; }
        if (string.IsNullOrEmpty(host)) yield break;

        yield return $"https://icons.duckduckgo.com/ip3/{host}.ico";

        var root = QuickPanel.Core.LinkClassifier.RegistrableDomain(host);
        if (root != host)
        {
            yield return $"https://{root}/favicon.ico";
            yield return $"https://icons.duckduckgo.com/ip3/{root}.ico";
        }

        yield return $"https://www.google.com/s2/favicons?sz=128&domain={root}";
    }

    private static bool IsHttp(string s) =>
        s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Precarga en segundo plano los íconos de todas las apps configuradas.
    /// Se llama una sola vez, cuando ya hay un navegador compatible detectado.
    /// Con el respaldo en disco, en el segundo arranque esto no toca la red.</summary>
    public static void Preload()
    {
        if (_preloaded) return;
        _preloaded = true;

        var apps = SettingsService.Current.Apps.ToList();
        Task.Run(() =>
        {
            foreach (var app in apps)
            {
                var key = KeyFor(app);
                if (string.IsNullOrEmpty(key)) continue;

                // Memoria o disco primero: evita salir a la red por algo ya respaldado.
                if (TryGetCached(key) != null) continue;

                // Rutas locales no hace falta precargarlas. Las http pasan por
                // RetryInBackground (cadena completa de fuentes, _retrying, caché negativa
                // y aviso por IconUpdated).
                if (IsHttp(key)) RetryInBackground(key);
            }
        });
    }
}
