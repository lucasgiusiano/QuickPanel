using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using QuickPanel.Core;
using QuickPanel.Models;

namespace QuickPanel.Services.Downloads;

/// <summary>
/// Descargas de los paneles: WebView2 baja el archivo a una carpeta temporal y, al terminar,
/// se "rebota" al navegador anfitrión por loopback. Si el navegador no lo pide a tiempo,
/// se guarda en la carpeta Descargas del usuario.
/// </summary>
internal static class DownloadBridge
{
    // Apagar para no mostrar el aviso de inicio de descarga.
    private const bool ShowStartToast = true;

    private const int MaxNameLength = 150;
    private const int MaxExtLength = 20;
    private static readonly TimeSpan RequestWait = TimeSpan.FromSeconds(15);

    // ---------------------------------------------------------------- inicio de descarga

    public static void OnDownloadStarting(CoreWebView2DownloadStartingEventArgs e, AppEntry app, IntPtr hostHwnd)
    {
        // Sin switch o sin navegador anfitrión (modo escritorio): comportamiento normal de WebView2.
        if (!SettingsService.Current.SendDownloadsToBrowser || hostHwnd == IntPtr.Zero) return;

        // Todo lo que modifica e es sincrónico: tras un await WebView2 ya habría arrancado
        // la descarga con la ruta original (hay que usar un deferral para eso, y no hace falta).
        var name = SanitizeName(Path.GetFileName(e.ResultFilePath));

        string folder;
        try
        {
            folder = Path.Combine(LoopbackFileServer.TempRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }
        catch
        {
            return; // sin carpeta temporal: se deja la descarga como estaba
        }

        e.ResultFilePath = Path.Combine(folder, name);
        e.Handled = true; // sin el diálogo de descarga de WebView2; NO se cancela

        if (ShowStartToast)
            ToastService.Show(ToastKind.Info, string.Format(Loc.T("Download_Starting"), name), duration: TimeSpan.FromSeconds(3));

        var op = e.DownloadOperation;
        EventHandler<object>? handler = null;
        handler = (_, _) =>
        {
            try
            {
                switch (op.State)
                {
                    case CoreWebView2DownloadState.InProgress:
                        return;
                    case CoreWebView2DownloadState.Completed:
                        op.StateChanged -= handler;
                        // La ruta que WebView2 informa debería ser la que se fijó; si difiere, se usa la
                        // real (es la que existe en disco) y se deja constancia.
                        var actual = op.ResultFilePath;
                        if (!string.Equals(Path.GetFullPath(actual), Path.GetFullPath(Path.Combine(folder, name)),
                                StringComparison.OrdinalIgnoreCase))
                            Log($"ruta final distinta de la prevista: '{actual}'");
                        _ = ReboundAsync(actual, name, op.MimeType, hostHwnd);
                        break;
                    case CoreWebView2DownloadState.Interrupted:
                        op.StateChanged -= handler;
                        var reason = op.InterruptReason;
                        // Chromium puede tener aún abierto el parcial: borrado fuera de la UI y con un reintento.
                        _ = Task.Run(async () =>
                        {
                            if (DeleteTempFolder(folder)) return;
                            await Task.Delay(1000).ConfigureAwait(false);
                            DeleteTempFolder(folder);
                        });
                        if (reason != CoreWebView2DownloadInterruptReason.UserCanceled)
                            ToastService.Show(ToastKind.Error, string.Format(Loc.T("Download_Failed"), name), ReasonText(reason));
                        break;
                }
            }
            catch (Exception ex) { Log($"error en StateChanged: {ex.Message}"); }
        };
        op.StateChanged += handler;

        Log($"descarga iniciada ({app.Name}): {name}");
    }

    private static string ReasonText(CoreWebView2DownloadInterruptReason r) => r switch
    {
        CoreWebView2DownloadInterruptReason.NetworkFailed
            or CoreWebView2DownloadInterruptReason.NetworkTimeout
            or CoreWebView2DownloadInterruptReason.NetworkDisconnected
            or CoreWebView2DownloadInterruptReason.NetworkServerDown
            or CoreWebView2DownloadInterruptReason.NetworkInvalidRequest
            or CoreWebView2DownloadInterruptReason.ServerFailed
            or CoreWebView2DownloadInterruptReason.ServerNoRange
            or CoreWebView2DownloadInterruptReason.ServerBadContent
            or CoreWebView2DownloadInterruptReason.ServerUnauthorized
            or CoreWebView2DownloadInterruptReason.ServerCertificateProblem
            or CoreWebView2DownloadInterruptReason.ServerForbidden
            or CoreWebView2DownloadInterruptReason.ServerUnexpectedResponse
            or CoreWebView2DownloadInterruptReason.ServerContentLengthMismatch
            or CoreWebView2DownloadInterruptReason.ServerCrossOriginRedirect => Loc.T("Download_ErrNetwork"),
        CoreWebView2DownloadInterruptReason.FileNoSpace => Loc.T("Download_ErrDisk"),
        CoreWebView2DownloadInterruptReason.FileAccessDenied
            or CoreWebView2DownloadInterruptReason.FileBlockedByPolicy
            or CoreWebView2DownloadInterruptReason.FileSecurityCheckFailed
            or CoreWebView2DownloadInterruptReason.FileMalicious => Loc.T("Download_ErrBlocked"),
        _ => Loc.T("Download_ErrGeneric"),
    };

    // ---------------------------------------------------------------- rebote al navegador

    internal static async Task ReboundAsync(string path, string name, string? mime, IntPtr hostHwnd)
    {
        LoopbackFileServer.Registration? reg = null;
        try
        {
            // El servidor sólo borra/entrega archivos bajo TempRoot: si la ruta real quedó afuera,
            // no se registra y se guarda directo en Descargas.
            if (!IsInsideTempRoot(Path.GetFullPath(path)))
            {
                Log($"ruta fuera de la carpeta temporal, se guarda directo: {name}");
                SaveToDownloads(path, name);
                return;
            }

            reg = LoopbackFileServer.Register(path, name, mime, onUnserved: p => SaveToDownloadsCore(p, name));
            // ShellExecute puede bloquear: fuera del hilo que llama (puede ser el de UI).
            bool opened = await Task.Run(() => BrowserLauncher.Open(hostHwnd, reg.Url)).ConfigureAwait(false);
            if (opened)
                await Task.WhenAny(reg.Requested, Task.Delay(RequestWait)).ConfigureAwait(false);

            if (reg.Requested.IsCompletedSuccessfully)
            {
                Log($"rebote OK: {name}");
                return;
            }
            if (reg.Requested.IsCanceled)
            {
                // El servidor ya liberó la entrada (TTL/apagado) y el dueño es onUnserved.
                Log($"el servidor liberó el archivo: {name}");
                return;
            }

            if (LoopbackFileServer.TryUnregister(reg.Token))
            {
                Log($"el navegador no pidió el archivo, se guarda en Descargas: {name}");
                SaveToDownloads(path, name);
            }
            // Si TryUnregister devuelve false, el GET empezó justo en el límite de los 15 s:
            // el servidor ya es dueño del archivo (lo borra al terminar o lo entrega a
            // onUnserved si falla), así que se considera éxito y no se toca nada.
        }
        catch (Exception ex)
        {
            Log($"error en rebote: {ex.Message}");
            try
            {
                // Sólo si el archivo vuelve a ser nuestro: sin registro (Register lanzó, la entrada
                // no llegó a existir) o si TryUnregister lo recupera. Si no, el dueño es el servidor.
                if (reg == null || LoopbackFileServer.TryUnregister(reg.Token))
                    SaveToDownloads(path, name);
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- respaldo: Descargas

    /// <summary>Para caminos que pueden correr en UI: encola el guardado en el pool y vuelve.</summary>
    private static void SaveToDownloads(string path, string name) =>
        // Se registra en el servidor para que Shutdown espere el movimiento al salir de la app.
        LoopbackFileServer.Track(Task.Run(() => SaveToDownloadsCore(path, name)));

    /// <summary>
    /// Mueve el archivo a Descargas de forma SINCRÓNICA (el movimiento puede ser entre volúmenes y
    /// bloquear: llamar sólo desde un hilo de pool). onUnserved lo usa directo para que la espera
    /// de Shutdown cubra el movimiento real y no se pierda la descarga al salir de la app.
    /// </summary>
    private static void SaveToDownloadsCore(string path, string name)
    {
        const int maxAttempts = 3;
        for (int attempt = 1; ; attempt++)
        {
            string dest;
            try
            {
                var dir = DownloadsFolder();
                Directory.CreateDirectory(dir);
                // Se recalcula en cada intento: el destino pudo ocuparse mientras tanto.
                dest = UniqueDestination(dir, name);
                File.Move(path, dest);
                DeleteTempFolderIfEmpty(Path.GetDirectoryName(path));
                Log($"guardado en Descargas: {dest}");
            }
            catch (IOException ex) when (attempt < maxAttempts)
            {
                // Antivirus/indexador pueden tener el archivo tomado un instante.
                Log($"reintento {attempt} al guardar en Descargas: {ex.Message}");
                Thread.Sleep(400);
                continue;
            }
            catch (Exception ex)
            {
                Log($"no se pudo guardar en Descargas: {ex.Message}");
                ToastService.Show(ToastKind.Error, string.Format(Loc.T("Download_Failed"), name), Loc.T("Download_ErrGeneric"));
                return;
            }

            // Fuera del try: un fallo del aviso no es un fallo del movimiento ni debe reintentarlo.
            try
            {
                ToastService.Show(ToastKind.Warning, Loc.T("Download_SavedLocally"), name,
                    actionLabel: Loc.T("Download_Show"),
                    action: () =>
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{dest}\"") { UseShellExecute = false });
                        }
                        catch { }
                    });
            }
            catch (Exception ex) { Log($"error al mostrar el aviso: {ex.Message}"); }
            return;
        }
    }

    private static string UniqueDestination(string dir, string name)
    {
        var dest = Path.Combine(dir, name);
        if (!File.Exists(dest)) return dest;
        var baseName = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (int i = 1; ; i++)
        {
            dest = Path.Combine(dir, $"{baseName} ({i}){ext}");
            if (!File.Exists(dest)) return dest;
        }
    }

    // ---------------------------------------------------------------- utilidades

    /// <summary>Quita caracteres inválidos, recorta a 150 conservando la extensión si es razonable.</summary>
    private static string SanitizeName(string? raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string((raw ?? "").Where(c => Array.IndexOf(invalid, c) < 0).ToArray()).Trim();

        if (name.Length > MaxNameLength)
        {
            var ext = Path.GetExtension(name);
            // Se decide ANTES del ajuste por sustitutos: si no, un cut-- dejaría cut != MaxNameLength
            // y se agregaría una extensión larga que no corresponde conservar.
            bool keepExt = ext.Length <= MaxExtLength && ext.Length < MaxNameLength;
            int cut = keepExt ? MaxNameLength - ext.Length : MaxNameLength;
            // No partir un par sustituto (emoji, etc.): quedaría un carácter inválido suelto.
            if (cut > 0 && char.IsHighSurrogate(name[cut - 1])) cut--;
            name = name.Substring(0, cut) + (keepExt ? ext : "");
            name = name.Trim();
        }

        // Windows no admite nombres terminados en punto o espacio.
        name = name.TrimEnd('.', ' ');
        if (name.Length == 0 || name == "." || name == "..") return "descarga";

        // Nombres reservados de dispositivo (CON, NUL, COM1...): valen también con extensión (CON.txt).
        int dot = name.IndexOf('.');
        var stem = (dot >= 0 ? name.Substring(0, dot) : name).TrimEnd(' ');
        if (IsReservedDeviceName(stem)) name = "_" + name;
        return name;
    }

    private static bool IsReservedDeviceName(string stem)
    {
        if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("CONIN$", StringComparison.OrdinalIgnoreCase) || stem.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase))
            return true;
        return stem.Length == 4 && stem[3] >= '0' && stem[3] <= '9'
            && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsInsideTempRoot(string fullPath)
    {
        const StringComparison cmp = StringComparison.OrdinalIgnoreCase;
        var prefix = LoopbackFileServer.TempRoot + Path.DirectorySeparatorChar;
        if (fullPath.StartsWith(prefix, cmp)) return true;
        // Puede venir en formato 8.3; se reintenta con la ruta larga (sólo funciona si existe).
        return LoopbackFileServer.ToLongPath(fullPath).StartsWith(prefix, cmp);
    }

    /// <summary>Devuelve true si la carpeta ya no existe (borrada o inexistente).</summary>
    private static bool DeleteTempFolder(string folder)
    {
        try
        {
            var full = Path.GetFullPath(folder);
            if (!IsInsideTempRoot(full)) return true; // no es nuestra: no se toca ni se reintenta
            if (Directory.Exists(full)) Directory.Delete(full, true);
            return true;
        }
        catch { return false; }
    }

    private static void DeleteTempFolderIfEmpty(string? folder)
    {
        try
        {
            if (folder == null) return;
            var full = Path.GetFullPath(folder);
            if (IsInsideTempRoot(full) && Directory.Exists(full)
                && !Directory.EnumerateFileSystemEntries(full).Any())
                Directory.Delete(full);
        }
        catch { }
    }

    private static void Log(string msg)
    {
        if (!DebugLog.Enabled) return;
        try { DebugLog.Write("[DownloadBridge] " + msg); } catch { }
    }

    // ---------------------------------------------------------------- carpeta Descargas

    private static readonly Guid FolderIdDownloads = new("374DE290-123F-4565-9164-39C4925E467B");

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    private static string DownloadsFolder()
    {
        try
        {
            var id = FolderIdDownloads;
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var ptr) == 0 && ptr != IntPtr.Zero)
            {
                try
                {
                    var p = Marshal.PtrToStringUni(ptr);
                    if (!string.IsNullOrWhiteSpace(p)) return p;
                }
                finally { Marshal.FreeCoTaskMem(ptr); }
            }
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
}
