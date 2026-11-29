using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using QuickPanel.Core;

namespace QuickPanel.Services.Downloads;

/// <summary>
/// Abre una URL local (loopback) en el navegador "anfitrión", es decir, aquel cuya ventana
/// contiene el panel, para que sea ese navegador quien descargue el archivo.
/// </summary>
internal static class BrowserLauncher
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const string LoopbackPrefix = "http://127.0.0.1:";

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    /// <summary>Ruta completa del .exe del proceso dueño de la ventana; null si no se puede.</summary>
    public static string? HostExeFor(IntPtr hwnd)
    {
        try
        {
            Win32.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0 || pid == (uint)Environment.ProcessId) return null;

            // No se usa Process.MainModule: falla con procesos elevados o de otra arquitectura
            // (la app también se publica x86 y el navegador suele ser x64).
            var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                uint size = (uint)sb.Capacity;
                if (!QueryFullProcessImageName(h, 0, sb, ref size)) return null;
                var path = sb.ToString();
                return File.Exists(path) ? path : null;
            }
            finally { CloseHandle(h); }
        }
        catch { return null; }
    }

    // TODO: con varios perfiles de Chromium la URL se abre en el último perfil usado; acá iría
    // la detección del perfil de la ventana anfitriona para pasar --profile-directory. Por ahora null.
    public static string? ProfileDirectoryFor(IntPtr hwnd) => null;

    /// <summary>
    /// Abre la URL. hostHwnd puede ser IntPtr.Zero (se usa el navegador por defecto).
    /// Devuelve true si algún intento lanzó el proceso.
    /// </summary>
    public static bool Open(IntPtr hostHwnd, string url)
    {
        // Este lanzador nunca debe recibir argumentos arbitrarios: solo loopback propio.
        if (url == null || !url.StartsWith(LoopbackPrefix, StringComparison.Ordinal)) return false;

        // 1) Navegador anfitrión (exe de la ventana que contiene el panel).
        var exe = hostHwnd != IntPtr.Zero ? HostExeFor(hostHwnd) : null;
        if (exe != null)
        {
            try
            {
                var profile = ProfileDirectoryFor(hostHwnd);
                var args = profile != null
                    ? $"--profile-directory=\"{profile}\" \"{url}\""
                    : $"\"{url}\"";
                using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
                if (DebugLog.Enabled) DebugLog.Write($"[BrowserLauncher] anfitrión: {exe}");
                return true;
            }
            catch (Exception ex)
            {
                if (DebugLog.Enabled) DebugLog.Write($"[BrowserLauncher] falló anfitrión: {ex.Message}");
            }
        }

        // 2) Navegador Chromium por defecto (el shell resuelve App Paths).
        var proc = BrowserService.DefaultChromiumProcess();
        if (proc != null)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(proc + ".exe", $"\"{url}\"") { UseShellExecute = true });
                if (DebugLog.Enabled) DebugLog.Write($"[BrowserLauncher] Chromium por defecto: {proc}");
                return true;
            }
            catch (Exception ex)
            {
                if (DebugLog.Enabled) DebugLog.Write($"[BrowserLauncher] falló Chromium por defecto: {ex.Message}");
            }
        }

        // 3) Navegador por defecto del sistema, aunque no sea Chromium.
        try
        {
            using var p = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            if (DebugLog.Enabled) DebugLog.Write("[BrowserLauncher] navegador por defecto del sistema");
            return true;
        }
        catch (Exception ex)
        {
            if (DebugLog.Enabled) DebugLog.Write($"[BrowserLauncher] falló navegador por defecto: {ex.Message}");
            return false;
        }
    }
}
