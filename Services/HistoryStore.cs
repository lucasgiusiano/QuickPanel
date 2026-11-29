using System.IO;
using System.Text.Json;

namespace QuickPanel.Services;

/// <summary>
/// Historial de navegación por app (appId → URLs, más reciente primero, máx. 20), guardado
/// en <c>%AppData%\QuickPanel\history.json</c>, FUERA de settings.json.
///
/// Antes vivía en AppEntry.History y cada página visitada reescribía settings.json y lo
/// marcaba para subir a la nube. Es dato local y de alta frecuencia: no se sincroniza ni
/// toca SettingsService.IsDirty/Changed. Está indexado por appId (y no colgado de AppEntry)
/// porque el sync/importación reemplaza los objetos AppEntry y el historial se perdería.
///
/// La escritura se difiere 3 s (debounce) y se hace en un hilo de fondo; Flush() fuerza
/// la escritura sincrónica al cerrar la app.
/// </summary>
public static class HistoryStore
{
    private const int MaxPerApp = 20;
    private const int DebounceMs = 3000;

    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickPanel");
    private static readonly string HistoryPath  = Path.Combine(Dir, "history.json");
    private static readonly string SettingsPath = Path.Combine(Dir, "settings.json");

    private static Dictionary<string, List<string>> _data = new();
    private static readonly object _lock = new();       // protege _data y las versiones
    private static readonly object _writeLock = new();  // serializa las escrituras a disco
    private static long _version;
    private static long _writtenVersion;
    private static System.Threading.Timer? _timer;

    /// <summary>Carga el historial. Si history.json no existe, migra una vez el historial
    /// que versiones anteriores guardaban dentro de settings.json (AppEntry.History).
    /// Llamar al arrancar, después de SettingsService.Load().</summary>
    public static void Load()
    {
        if (File.Exists(HistoryPath))
        {
            try
            {
                var d = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(HistoryPath));
                if (d != null) Sanitize(d);
            }
            catch (JsonException)
            {
                // JSON corrupto: se aparta como .bad (queda ahí para recuperarlo a mano) y se
                // migra desde settings.json en vez de arrancar vacío para siempre.
                try
                {
                    File.Move(HistoryPath, HistoryPath + ".bad", overwrite: true);
                }
                catch { return; } // no se pudo apartar: arrancar vacío como antes
                Migrate();
                return;
            }
            catch { /* IO/archivo bloqueado: arrancar vacío; no se sobrescribe hasta que haya un cambio */ }
            return;
        }

        Migrate();
    }

    /// <summary>Sanea lo leído de disco: descarta claves/URLs vacías, recorta a 20 por app y
    /// poda appIds que ya no existen en la config. Si cambió algo, marca para reescribir.</summary>
    private static void Sanitize(Dictionary<string, List<string>> raw)
    {
        var validIds = SettingsService.Current.Apps.Select(a => a.Id).ToHashSet();
        var clean = new Dictionary<string, List<string>>();
        bool changed = false;

        foreach (var (id, urls) in raw)
        {
            if (string.IsNullOrEmpty(id) || urls == null || !validIds.Contains(id)) { changed = true; continue; }

            var list = urls.Where(u => !string.IsNullOrEmpty(u)).Take(MaxPerApp).ToList();
            if (list.Count != urls.Count) changed = true;
            if (list.Count == 0) { changed = true; continue; }
            clean[id] = list;
        }

        lock (_lock) { _data = clean; }
        if (changed) MarkDirty();
    }

    /// <summary>Lee UNA vez el settings.json crudo y copia "Apps[].History" a history.json,
    /// escribiéndolo sincrónicamente antes de que un Save() reescriba settings.json sin él.</summary>
    private static void Migrate()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;

            var found = new Dictionary<string, List<string>>();
            using (var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath)))
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("Apps", out var apps) ||
                    apps.ValueKind != JsonValueKind.Array) return;

                foreach (var app in apps.EnumerateArray())
                {
                    if (app.ValueKind != JsonValueKind.Object ||
                        !app.TryGetProperty("Id", out var idEl) || idEl.ValueKind != JsonValueKind.String ||
                        !app.TryGetProperty("History", out var hEl) || hEl.ValueKind != JsonValueKind.Array)
                        continue;

                    var id = idEl.GetString();
                    if (string.IsNullOrEmpty(id)) continue;

                    var urls = new List<string>();
                    foreach (var u in hEl.EnumerateArray())
                    {
                        var s = u.ValueKind == JsonValueKind.String ? u.GetString() : null;
                        if (!string.IsNullOrEmpty(s) && urls.Count < MaxPerApp) urls.Add(s);
                    }
                    if (urls.Count > 0) found[id] = urls;
                }
            }

            if (found.Count == 0) return;

            lock (_lock) { _data = found; }
            // Si no se pudo escribir, queda sucio: el debounce/Flush reintenta. Sin esto, el
            // próximo Save() de settings.json (ya sin History) perdería el historial para siempre.
            if (!WriteSnapshot(found)) MarkDirty();
        }
        catch { /* migración best-effort: sin historial previo no pasa nada grave */ }
    }

    /// <summary>Copia del historial de una app (para el menú). Más reciente primero.</summary>
    public static IReadOnlyList<string> Get(string appId)
    {
        lock (_lock)
        {
            return _data.TryGetValue(appId, out var l) ? l.ToList() : new List<string>();
        }
    }

    /// <summary>Registra una visita: deduplica, la pone al frente y recorta a 20.</summary>
    public static void Record(string appId, string url)
    {
        lock (_lock)
        {
            if (!_data.TryGetValue(appId, out var l)) _data[appId] = l = new List<string>();
            l.RemoveAll(u => string.Equals(u, url, StringComparison.OrdinalIgnoreCase));
            l.Insert(0, url);
            if (l.Count > MaxPerApp) l.RemoveRange(MaxPerApp, l.Count - MaxPerApp);
        }
        MarkDirty();
    }

    /// <summary>Borra el historial de una app.</summary>
    public static void Clear(string appId)
    {
        bool removed;
        lock (_lock) { removed = _data.Remove(appId); }
        if (removed) MarkDirty();
    }

    /// <summary>Marca cambios pendientes y (re)programa la escritura con debounce de 3 s.</summary>
    public static void MarkDirty()
    {
        lock (_lock)
        {
            _version++;
            _timer ??= new System.Threading.Timer(_ => WriteIfDirty(), null,
                System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            _timer.Change(DebounceMs, System.Threading.Timeout.Infinite);
        }
    }

    /// <summary>Detiene el debounce y escribe ya, sincrónicamente, si hay cambios sin guardar.
    /// Para el cierre de la app.</summary>
    public static void Flush()
    {
        lock (_lock)
        {
            _timer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
        }
        WriteIfDirty();
    }

    /// <summary>Toma un snapshot y lo escribe si hay cambios. Seguro entre hilos: las
    /// escrituras se serializan con _writeLock.</summary>
    private static void WriteIfDirty()
    {
        try
        {
            lock (_writeLock)
            {
                Dictionary<string, List<string>> snap;
                long snapVersion;
                lock (_lock)
                {
                    if (_version == _writtenVersion) return;
                    snap = _data.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
                    snapVersion = _version;
                }

                if (WriteSnapshot(snap))
                {
                    // Si cambió mientras se escribía, sigue sucio y el MarkDirty ya reprogramó el timer.
                    lock (_lock) { if (_writtenVersion < snapVersion) _writtenVersion = snapVersion; }
                }
                else
                {
                    // Falló la escritura: reintentar más tarde.
                    lock (_lock) { _timer?.Change(DebounceMs, System.Threading.Timeout.Infinite); }
                }
            }
        }
        catch { /* el historial es opcional: no romper la app por IO */ }
    }

    /// <summary>Escribe a un temporal y lo mueve, para que nunca quede un archivo a medias.</summary>
    private static bool WriteSnapshot(Dictionary<string, List<string>> snap)
    {
        var tmp = HistoryPath + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(tmp, JsonSerializer.Serialize(snap));
            File.Move(tmp, HistoryPath, overwrite: true);
            return true;
        }
        catch
        {
            try { File.Delete(tmp); } catch { }
            return false;
        }
    }
}
