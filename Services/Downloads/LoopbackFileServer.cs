using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickPanel.Services.Downloads;

/// <summary>
/// Servidor HTTP mínimo en loopback que sirve UNA vez un archivo descargado, para que el
/// navegador del usuario lo baje como descarga normal (Content-Disposition: attachment).
/// No usa HttpListener (requeriría URLACL): parser HTTP/1.1 propio sobre TcpListener.
/// </summary>
internal static class LoopbackFileServer
{
    public sealed record Registration(string Url, string Token, Task Requested);

    private enum EntryState { Available, Serving }

    private sealed class Entry
    {
        public required string Token { get; init; }
        public required string FilePath { get; init; }
        public required string FileName { get; init; }
        public string? Mime { get; init; }
        public Action<string>? OnUnserved { get; init; }
        public DateTime ExpiresUtc { get; init; }
        public EntryState State { get; set; } = EntryState.Available;
        // Shutdown la marcó mientras se estaba sirviendo (bajo _lock): el dueño del archivo pasa
        // a ser el camino de fin de envío de ServeGetAsync (borra si terminó, onUnserved si falló).
        public bool Abandoned { get; set; }
        // Se completa cuando ServeGetAsync terminó del todo (stream cerrado y dueño resuelto).
        public TaskCompletionSource ServeDone { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        // Se completa con resultado si el navegador empezó a bajar el archivo, y se cancela si la
        // entrada sale sin haberse servido (TryUnregister, TTL, Shutdown).
        public TaskCompletionSource Requested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // Dueño único del archivo de cada entrada (siempre exactamente uno):
    //  - Available -> TryUnregister(true): el llamador (bridge) lo guarda en Descargas.
    //  - Available -> TTL (Sweep) o Shutdown: Release (onUnserved o borrado).
    //  - Serving, éxito: CompleteServing/FinishServing lo borra.
    //  - Serving, fallo con TTL vencido: Release.
    //  - Serving + Shutdown (Abandoned): el fin de envío de ServeGetAsync borra (éxito) o hace Release (fallo).
    // Cada transición ocurre bajo _lock quitando la entrada del diccionario (o marcando Abandoned),
    // de modo que sólo un camino la "gana".

    private const int MaxConnections = 16;
    private const int MaxHeaderBytes = 8192;
    private const int ChunkSize = 64 * 1024;
    private static readonly TimeSpan EntryTtl = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan IdleStop = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SweepEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HeaderTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WriteIdleTimeout = TimeSpan.FromSeconds(30);

    // \z (y no $) para que un "\n" final no se cuele en la validación.
    private static readonly Regex MimeRegex = new(@"\A[A-Za-z0-9!#$&^_.+-]+/[A-Za-z0-9!#$&^_.+-]+\z", RegexOptions.Compiled);

    // Cantidad de errores de accept seguidos tras los cuales se detiene el listener.
    private const int MaxConsecutiveAcceptErrors = 20;

    // Un único lock protege todo el estado mutable de abajo.
    private static readonly object _lock = new();
    private static readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    // Tokens ya enviados completos (-> hora), para responder 410 hasta pasado el TTL.
    private static readonly Dictionary<string, DateTime> _done = new(StringComparer.Ordinal);
    private static TcpListener? _listener;
    private static CancellationTokenSource? _cts;
    private static Timer? _sweepTimer;
    private static Timer? _idleTimer;
    private static int _port;
    private static int _connections;

    // Release de entradas vencidas (Sweep) en curso, bajo _lock: Shutdown también los espera.
    private static readonly HashSet<Task> _releasing = new();

    public static string TempRoot { get; } = ComputeTempRoot();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathName(string lpszShortPath, StringBuilder lpszLongPath, uint cchBuffer);

    /// <summary>Expande nombres 8.3 (p. ej. USUARIO~1) a la ruta larga; si falla, deja la ruta como está.</summary>
    internal static string ToLongPath(string path)
    {
        try
        {
            var sb = new StringBuilder(512);
            uint n = GetLongPathName(path, sb, (uint)sb.Capacity);
            if (n >= sb.Capacity)
            {
                sb = new StringBuilder((int)n + 1);
                n = GetLongPathName(path, sb, (uint)sb.Capacity);
            }
            if (n > 0 && n < sb.Capacity) return sb.ToString();
        }
        catch { }
        return path;
    }

    private static string ComputeTempRoot()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "QuickPanel", "dl"));
        // GetLongPathName exige que la ruta exista.
        try { Directory.CreateDirectory(root); } catch { }
        return ToLongPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    // ---------------------------------------------------------------- API pública

    public static Registration Register(string filePath, string fileName, string? mime, Action<string>? onUnserved = null)
    {
        var bytes = RandomNumberGenerator.GetBytes(16);
        var token = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        // Todo lo que puede lanzar va antes de insertar la entrada: si algo falla, el diccionario
        // queda intacto y el archivo sigue siendo del llamador.
        var escapedName = Uri.EscapeDataString(fileName);
        var entry = new Entry
        {
            Token = token,
            FilePath = filePath,
            FileName = fileName,
            Mime = mime,
            OnUnserved = onUnserved,
            ExpiresUtc = DateTime.UtcNow + EntryTtl,
        };

        string url;
        lock (_lock)
        {
            EnsureStartedLocked();
            url = $"http://127.0.0.1:{_port}/{token}/{escapedName}";
            // Reinicia el apagado por inactividad.
            _idleTimer?.Change(IdleStop, Timeout.InfiniteTimeSpan);
            _entries[token] = entry; // lo último: nada puede lanzar después
        }
        Log($"registrado '{fileName}'");
        return new Registration(url, token, entry.Requested.Task);
    }

    public static bool TryUnregister(string token)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(token, out var e) && e.State == EntryState.Available)
            {
                _entries.Remove(token);
                // Sale sin haberse servido: el llamador pasa a ser el dueño del archivo.
                e.Requested.TrySetCanceled();
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Registra una tarea de guardado externa (p. ej. mover a Descargas) para que Shutdown la espere.
    /// Si el servidor ya se apagó igual se registra (no lanza): sólo queda en el conjunto hasta terminar.
    /// </summary>
    internal static void Track(Task t)
    {
        lock (_lock) _releasing.Add(t);
        _ = t.ContinueWith(done => { lock (_lock) _releasing.Remove(done); }, TaskScheduler.Default);
    }

    public static void Shutdown()
    {
        var available = new List<Entry>();
        var waits = new List<Task>();
        lock (_lock)
        {
            foreach (var e in _entries.Values)
            {
                if (e.State == EntryState.Serving)
                {
                    // El FileStream sigue abierto (FileShare.Read impide mover/borrar): no se libera acá.
                    // El fin de envío de ServeGetAsync resuelve el dueño; StopLocked cancela el envío.
                    e.Abandoned = true;
                    waits.Add(e.ServeDone.Task);
                }
                else available.Add(e);
            }
            _entries.Clear();
            _done.Clear();
            // Release disparados por Sweep que aún no terminaron: también se esperan.
            waits.AddRange(_releasing);
            StopLocked();
        }
        if (available.Count == 0 && waits.Count == 0) return;
        // En un hilo de pool (como pide el contrato) pero esperando un poco: al salir de la
        // app el proceso podría terminar antes de que se borren los archivos. Tope total de 3 s.
        // Limitación conocida: un movimiento entre volúmenes más largo que eso puede cortarse al
        // terminar el proceso; el archivo queda en TEMP y CleanupStale lo borra pasado 1 día.
        var tasks = available.Select(e => Task.Run(() => Release(e))).Concat(waits).ToArray();
        try { Task.WaitAll(tasks, TimeSpan.FromSeconds(3)); } catch { }
    }

    /// <summary>
    /// Borra carpetas temporales viejas (> 1 día). Hace E/S de disco: llamar fuera del hilo de UI
    /// (App ya lo hace con Task.Run). Respeta las carpetas de archivos registrados o en envío.
    /// </summary>
    public static void CleanupStale()
    {
        try
        {
            if (!Directory.Exists(TempRoot)) return;
            var limit = DateTime.UtcNow.AddDays(-1);
            foreach (var dir in Directory.EnumerateDirectories(TempRoot))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(dir) >= limit) continue;
                    // Sólo la decisión va bajo el lock; el borrado (E/S lenta) se hace afuera.
                    // Una carpeta de más de un día no la recibe un Register nuevo (usa GUID propio).
                    // Bajo el lock sólo se copian las rutas; la normalización (P/Invoke, E/S) va afuera.
                    string[] paths;
                    lock (_lock) paths = _entries.Values.Select(e => e.FilePath).ToArray();

                    bool inUse = false;
                    var fullDir = ToLongPath(Path.GetFullPath(dir)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    foreach (var fp in paths)
                    {
                        var parent = Path.GetDirectoryName(ToLongPath(Path.GetFullPath(fp)));
                        if (parent != null && string.Equals(
                                parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                                fullDir, StringComparison.OrdinalIgnoreCase))
                        {
                            inUse = true;
                            break;
                        }
                    }
                    if (!inUse) Directory.Delete(dir, true);
                }
                catch { }
            }
        }
        catch { }
    }

    // ---------------------------------------------------------------- arranque / parada

    private static void EnsureStartedLocked()
    {
        if (_listener != null) return;
        var listener = new TcpListener(IPAddress.Loopback, 0); // solo loopback, nunca Any
        // Evita que otro proceso comparta el puerto; si la propiedad no se puede fijar, se sigue igual.
        try { listener.ExclusiveAddressUse = true; } catch { }
        listener.Start();
        _port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _listener = listener;
        _cts = new CancellationTokenSource();
        _sweepTimer = new Timer(_ => Sweep(), null, SweepEvery, SweepEvery);
        _idleTimer = new Timer(_ => IdleCheck(), null, IdleStop, Timeout.InfiniteTimeSpan);
        var ct = _cts.Token;
        var port = _port;
        _ = Task.Run(() => AcceptLoopAsync(listener, port, ct));
        Log($"servidor iniciado en 127.0.0.1:{port}");
    }

    private static void StopLocked()
    {
        if (_listener == null) return;
        try { _cts?.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        _sweepTimer?.Dispose();
        _idleTimer?.Dispose();
        _cts?.Dispose();
        _sweepTimer = null;
        _idleTimer = null;
        _cts = null;
        _listener = null;
        Log($"servidor detenido (puerto {_port})");
    }

    private static void IdleCheck()
    {
        try
        {
            lock (_lock)
            {
                if (_listener == null) return;
                if (_entries.Count == 0) StopLocked();
                else _idleTimer?.Change(IdleStop, Timeout.InfiniteTimeSpan);
            }
        }
        catch { }
    }

    private static void Sweep()
    {
        List<Entry>? expired = null;
        try
        {
            var now = DateTime.UtcNow;
            lock (_lock)
            {
                foreach (var e in _entries.Values)
                {
                    // Serving se deja terminar; si falla se trata como vencida (ver FailServing).
                    if (e.State == EntryState.Available && now > e.ExpiresUtc)
                        (expired ??= new()).Add(e);
                }
                if (expired != null)
                    foreach (var e in expired)
                    {
                        _entries.Remove(e.Token);
                        // Se lanza y registra bajo el lock: así Shutdown (que también lo toma) lo ve y lo espera.
                        var entry = e;
                        var t = Task.Run(() => Release(entry));
                        _releasing.Add(t);
                        _ = t.ContinueWith(done => { lock (_lock) _releasing.Remove(done); }, TaskScheduler.Default);
                    }

                List<string>? old = null;
                foreach (var kv in _done)
                    if (now - kv.Value > EntryTtl) (old ??= new()).Add(kv.Key);
                if (old != null)
                    foreach (var k in old) _done.Remove(k);
            }
        }
        catch { }

        if (expired == null) return;
        foreach (var e in expired)
            Log($"vencido '{e.FileName}'");
    }

    /// <summary>Entrega el archivo a onUnserved (que pasa a ser su dueño) o lo borra si no hay callback.</summary>
    private static void Release(Entry e)
    {
        // Si nunca se sirvió, avisa al bridge de que el servidor ya resolvió el archivo (no-op si ya se pidió).
        e.Requested.TrySetCanceled();
        try
        {
            if (e.OnUnserved != null) e.OnUnserved(e.FilePath);
            else SafeDelete(e.FilePath);
        }
        catch { }
    }

    // ---------------------------------------------------------------- accept / conexión

    private static async Task AcceptLoopAsync(TcpListener listener, int port, CancellationToken ct)
    {
        int consecutiveErrors = 0;
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                consecutiveErrors = 0;
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException ex)
            {
                if (ct.IsCancellationRequested) break;
                if (++consecutiveErrors >= MaxConsecutiveAcceptErrors)
                {
                    // Listener roto: se detiene (sólo si sigue siendo el vigente); el próximo Register lo relanza.
                    lock (_lock)
                    {
                        if (ReferenceEquals(_listener, listener)) StopLocked();
                    }
                    Log($"{consecutiveErrors} errores de accept seguidos, servidor detenido: {ex.SocketErrorCode}");
                    break;
                }
                try { await Task.Delay(50, ct).ConfigureAwait(false); } catch { break; }
                continue;
            }
            catch
            {
                if (ct.IsCancellationRequested) break;
                try { await Task.Delay(50, ct).ConfigureAwait(false); } catch { break; }
                continue;
            }

            if (Interlocked.Increment(ref _connections) > MaxConnections)
            {
                Interlocked.Decrement(ref _connections);
                try { client.Dispose(); } catch { }
                continue;
            }
            _ = Task.Run(() => HandleConnectionAsync(client, port, ct));
        }
    }

    private static async Task HandleConnectionAsync(TcpClient client, int port, CancellationToken ct)
    {
        try
        {
            using (client)
            {
                client.NoDelay = true;
                var ns = client.GetStream();
                try
                {
                    await ProcessAsync(ns, port, ct).ConfigureAwait(false);
                }
                finally
                {
                    try { client.Client.Shutdown(SocketShutdown.Send); } catch { }
                }
            }
        }
        catch { }
        finally
        {
            Interlocked.Decrement(ref _connections);
        }
    }

    private static async Task ProcessAsync(NetworkStream ns, int port, CancellationToken ct)
    {
        // ---- Lectura de encabezados: tope 8 KB y 5 s totales.
        var buf = new byte[MaxHeaderBytes];
        int total = 0, end = -1;
        try
        {
            using var hdrCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            hdrCts.CancelAfter(HeaderTimeout);
            while (true)
            {
                int n = await ns.ReadAsync(buf.AsMemory(total, MaxHeaderBytes - total), hdrCts.Token).ConfigureAwait(false);
                if (n == 0) return; // el cliente cerró sin completar
                // El terminador puede quedar partido entre lecturas: se reexaminan los últimos 3 bytes previos.
                int from = Math.Max(0, total - 3);
                total += n;
                end = FindHeaderEnd(buf, from, total);
                if (end >= 0) break;
                if (total >= MaxHeaderBytes)
                {
                    await WriteErrorAsync(ns, 431, null, ct).ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException) { return; } // timeout: cerrar sin responder

        // ---- Parseo (sólo la sección de encabezados; el cuerpo se ignora).
        var text = Encoding.Latin1.GetString(buf, 0, end);
        var lines = text.Split("\r\n");
        var parts = lines[0].Split(' ');
        if (parts.Length != 3 || parts[0].Length == 0 || parts[1].Length == 0 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
        {
            await WriteErrorAsync(ns, 400, null, ct).ConfigureAwait(false);
            return;
        }
        string method = parts[0], target = parts[1];

        string? host = null;
        int hostCount = 0;
        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            int c = line.IndexOf(':');
            if (c <= 0)
            {
                await WriteErrorAsync(ns, 400, null, ct).ConfigureAwait(false);
                return;
            }
            if (line.AsSpan(0, c).Trim().Equals("Host", StringComparison.OrdinalIgnoreCase))
            {
                hostCount++;
                host = line.Substring(c + 1).Trim();
            }
        }
        if (hostCount > 1)
        {
            await WriteErrorAsync(ns, 400, null, ct).ConfigureAwait(false);
            return;
        }

        // ---- Validaciones en orden: método, Host (anti DNS-rebinding), target.
        bool head = method == "HEAD";
        if (method != "GET" && !head)
        {
            await WriteErrorAsync(ns, 405, "Allow: GET, HEAD\r\n", ct).ConfigureAwait(false);
            return;
        }
        if (!string.Equals(host, $"127.0.0.1:{port}", StringComparison.Ordinal))
        {
            await WriteErrorAsync(ns, 403, null, ct).ConfigureAwait(false);
            return;
        }
        if (target[0] != '/')
        {
            await WriteErrorAsync(ns, 400, null, ct).ConfigureAwait(false);
            return;
        }
        int cut = target.IndexOfAny(new[] { '?', '#' });
        var path = cut >= 0 ? target.Substring(1, cut - 1) : target.Substring(1);
        int slash = path.IndexOf('/');
        var token = slash >= 0 ? path.Substring(0, slash) : path;

        // ---- Búsqueda / transición de estado (bajo lock).
        int status = 0;
        Entry? entry = null;
        lock (_lock)
        {
            if (_done.ContainsKey(token)) status = 410;
            else if (!_entries.TryGetValue(token, out entry)) status = 404;
            else if (entry.State == EntryState.Available && DateTime.UtcNow > entry.ExpiresUtc) status = 404;
            else if (!head)
            {
                if (entry.State == EntryState.Serving) status = 410; // otro GET ya está enviando
                else entry.State = EntryState.Serving;
            }
        }
        if (status != 0 || entry == null)
        {
            await WriteErrorAsync(ns, status == 0 ? 404 : status, null, ct).ConfigureAwait(false);
            return;
        }

        if (head) await ServeHeadAsync(ns, entry, ct).ConfigureAwait(false);
        else await ServeGetAsync(ns, entry, ct).ConfigureAwait(false);
    }

    private static async Task ServeHeadAsync(NetworkStream ns, Entry entry, CancellationToken ct)
    {
        long length;
        try { length = new FileInfo(entry.FilePath).Length; }
        catch
        {
            await WriteErrorAsync(ns, 404, null, ct).ConfigureAwait(false);
            return;
        }
        await WriteAsync(ns, BuildOkHeaders(entry, length), ct).ConfigureAwait(false);
    }

    private static async Task ServeGetAsync(NetworkStream ns, Entry entry, CancellationToken ct)
    {
        try
        {
            FileStream fs;
            try
            {
                fs = new FileStream(entry.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
            }
            catch
            {
                FinishServing(entry, false);
                try { await WriteErrorAsync(ns, 404, null, ct).ConfigureAwait(false); } catch { }
                return;
            }

            bool ok = false;
            using (fs)
            {
                try
                {
                    entry.Requested.TrySetResult();
                    Log($"sirviendo '{entry.FileName}'");
                    await WriteAsync(ns, BuildOkHeaders(entry, fs.Length), ct).ConfigureAwait(false);

                    var chunk = new byte[ChunkSize];
                    int n;
                    while ((n = await fs.ReadAsync(chunk.AsMemory(), ct).ConfigureAwait(false)) > 0)
                        await WriteAsync(ns, chunk.AsMemory(0, n), ct).ConfigureAwait(false);
                    ok = true;
                }
                catch { }
            }

            // Recién acá el FileStream está cerrado: se puede mover/borrar el archivo.
            FinishServing(entry, ok);
        }
        finally
        {
            entry.ServeDone.TrySetResult(); // Shutdown espera esto
        }
    }

    /// <summary>
    /// Fin de un envío (con el FileStream ya cerrado): resuelve quién es el dueño del archivo.
    /// Todo se decide bajo _lock; la E/S se hace afuera.
    /// </summary>
    private static void FinishServing(Entry entry, bool ok)
    {
        bool delete = false, release = false;
        TaskCompletionSource? relTcs = null;
        lock (_lock)
        {
            if (entry.Abandoned)
            {
                // Shutdown ya sacó la entrada del diccionario y delegó el archivo en este camino.
                if (ok) delete = true; else release = true;
            }
            else if (_entries.TryGetValue(entry.Token, out var cur) && ReferenceEquals(cur, entry))
            {
                if (ok)
                {
                    _entries.Remove(entry.Token);
                    _done[entry.Token] = DateTime.UtcNow;
                    delete = true;
                }
                else if (DateTime.UtcNow > entry.ExpiresUtc)
                {
                    _entries.Remove(entry.Token);
                    release = true;
                }
                else entry.State = EntryState.Available; // el cliente puede reintentar hasta el TTL
            }

            // Se registra bajo el mismo lock para que Shutdown vea el Release y lo espere.
            if (release)
            {
                relTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _releasing.Add(relTcs.Task);
            }
        }

        if (delete)
        {
            Log($"servido '{entry.FileName}'");
            SafeDelete(entry.FilePath);
        }
        else if (release)
        {
            Log($"no servido (vencido o apagado) '{entry.FileName}'");
            try { Release(entry); }
            finally
            {
                lock (_lock) _releasing.Remove(relTcs!.Task);
                relTcs!.TrySetResult();
            }
        }
    }

    // ---------------------------------------------------------------- respuestas

    private static int FindHeaderEnd(byte[] buf, int from, int len)
    {
        for (int i = from; i + 3 < len; i++)
            if (buf[i] == '\r' && buf[i + 1] == '\n' && buf[i + 2] == '\r' && buf[i + 3] == '\n')
                return i;
        return -1;
    }

    private static string StatusText(int code) => code switch
    {
        200 => "OK",
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        410 => "Gone",
        431 => "Request Header Fields Too Large",
        _ => "Error",
    };

    private static Task WriteErrorAsync(NetworkStream ns, int code, string? extraHeaders, CancellationToken ct)
    {
        var s = $"HTTP/1.1 {code} {StatusText(code)}\r\n{extraHeaders}Content-Length: 0\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        return WriteAsync(ns, Encoding.Latin1.GetBytes(s), ct);
    }

    private static byte[] BuildOkHeaders(Entry entry, long length)
    {
        var mime = "application/octet-stream";
        if (entry.Mime != null)
        {
            var m = entry.Mime;
            int semi = m.IndexOf(';');
            if (semi >= 0) m = m.Substring(0, semi);
            m = m.Trim();
            if (MimeRegex.IsMatch(m) && !IsDangerousMime(m)) mime = m;
        }

        var ascii = new StringBuilder(entry.FileName.Length);
        foreach (var ch in entry.FileName)
            ascii.Append(ch < 0x20 || ch > 0x7E || ch == '"' || ch == '\\' ? '_' : ch);

        var s = "HTTP/1.1 200 OK\r\n" +
                $"Content-Type: {mime}\r\n" +
                $"Content-Length: {length}\r\n" +
                $"Content-Disposition: attachment; filename=\"{ascii}\"; filename*=UTF-8''{Uri.EscapeDataString(entry.FileName)}\r\n" +
                "Cache-Control: no-store\r\n" +
                "X-Content-Type-Options: nosniff\r\n" +
                "Content-Security-Policy: sandbox\r\n" +
                "Accept-Ranges: none\r\n" +
                "Connection: close\r\n\r\n";
        return Encoding.Latin1.GetBytes(s);
    }

    /// <summary>Tipos que el navegador podría ejecutar/renderizar con el origen loopback: se sirven como binario.</summary>
    private static bool IsDangerousMime(string m)
    {
        m = m.ToLowerInvariant();
        return m == "text/html" || m == "application/xhtml+xml" || m == "image/svg+xml"
            || m == "text/xml" || m == "application/xml" || m.EndsWith("+xml", StringComparison.Ordinal)
            || m == "text/javascript" || m == "application/javascript";
    }

    /// <summary>Escritura con timeout de inactividad: si el cliente no lee, se corta.</summary>
    private static async Task WriteAsync(NetworkStream ns, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(WriteIdleTimeout);
        await ns.WriteAsync(data, cts.Token).ConfigureAwait(false);
    }

    // ---------------------------------------------------------------- borrado seguro

    private static bool IsInsideRoot(string fullPath) =>
        fullPath.StartsWith(TempRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Borra el archivo y su carpeta padre (si queda vacía) sólo si están dentro de TempRoot.</summary>
    private static void SafeDelete(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (!IsInsideRoot(full))
            {
                // Puede venir en formato 8.3 (TempRoot está normalizado a ruta larga).
                full = ToLongPath(full);
                if (!IsInsideRoot(full)) return;
            }
            if (File.Exists(full)) File.Delete(full);
            var dir = Path.GetDirectoryName(full);
            if (dir != null && IsInsideRoot(dir) && Directory.Exists(dir)
                && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
        catch { }
    }

    private static void Log(string msg)
    {
        if (DebugLog.Enabled)
        {
            try { DebugLog.Write("[LoopbackFileServer] " + msg); } catch { }
        }
    }
}
