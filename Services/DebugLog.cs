using System.IO;

namespace QuickPanel.Services;

/// <summary>
/// Log de diagnóstico a <c>%AppData%\QuickPanel\debug.log</c>, apagado por defecto: se activa
/// con la variable de entorno QUICKPANEL_DEBUG=1 (leída una sola vez al arrancar).
/// Rota a debug.log.1 al pasar de 2 MB.
///
/// En rutas calientes, los llamadores deben hacer
/// <c>if (DebugLog.Enabled) DebugLog.Write($"...")</c> para no pagar la interpolación
/// del string cuando el log está apagado.
/// </summary>
public static class DebugLog
{
    public static readonly bool Enabled = Environment.GetEnvironmentVariable("QUICKPANEL_DEBUG") == "1";

    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object _lock = new();
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickPanel");
    private static readonly string LogPath = Path.Combine(Dir, "debug.log");

    public static void Write(string msg)
    {
        if (!Enabled) return;
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > MaxBytes)
                {
                    // Si la rotación falla (archivo bloqueado), igual se sigue escribiendo.
                    try { File.Move(LogPath, LogPath + ".1", overwrite: true); } catch { }
                }

                File.AppendAllText(LogPath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.CurrentManagedThreadId}] {msg}\n");
            }
        }
        catch { /* el log nunca debe romper la app */ }
    }
}

/// <summary>
/// Mediciones de tiempo, activas solo con QUICKPANEL_DEBUG=1. Apagado, <see cref="Scope"/> devuelve
/// un struct default (sin alocación ni lectura de reloj) y Dispose es un no-op.
/// Uso: <c>using var _ = PerfLog.Scope("nombre");</c>
/// </summary>
public static class PerfLog
{
    public static PerfScope Scope(string name, double thresholdMs = 0)
        => DebugLog.Enabled ? new PerfScope(name, thresholdMs, System.Diagnostics.Stopwatch.GetTimestamp()) : default;

    /// <summary>Marca de tiempo para spans que cruzan clases (0 si el log está apagado).</summary>
    public static long Now() => DebugLog.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;

    /// <summary>Loguea los ms transcurridos desde una marca tomada con <see cref="Now"/>.</summary>
    public static void Since(string name, long start)
    {
        if (start == 0 || !DebugLog.Enabled) return;
        var ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        DebugLog.Write($"[perf] {name} {ms:F1} ms");
    }
}

public readonly struct PerfScope : IDisposable
{
    private readonly string _name;
    private readonly double _thresholdMs;
    private readonly long _start;

    internal PerfScope(string name, double thresholdMs, long start)
    {
        _name = name;
        _thresholdMs = thresholdMs;
        _start = start;
    }

    public void Dispose()
    {
        if (_start == 0) return;
        var ms = System.Diagnostics.Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
        if (ms >= _thresholdMs) DebugLog.Write($"[perf] {_name} {ms:F1} ms");
    }
}
