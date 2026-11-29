using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using QuickPanel.Core;
using QuickPanel.Services;

// WinForms solo para NotifyIcon, namespace completo para evitar colisiones
using WinForms = System.Windows.Forms;

namespace QuickPanel;

public partial class App : Application
{
    private EdgeWindowMonitor? _monitor;
    private HotkeyService? _hotkeys;
    private WinForms.NotifyIcon? _tray;
    private static System.Threading.Mutex? _mutex;
    private static bool _ownsMutex; // solo la instancia que adquirió el mutex lo libera al salir

    private static bool _restarting; // reinicio en curso: OnExit no sincroniza y libera el mutex enseguida

    /// <summary>
    /// Reinicia QuickPanel (para aplicar el proxy): cierra todos los paneles, espera a que
    /// termine el proceso de navegador de WebView2 (así la nueva instancia no choca con el
    /// UserDataFolder compartido) y lanza una instancia nueva.
    /// Decisión ante fallo de lanzamiento: como a esa altura ya se cerraron paneles, hotkeys
    /// y monitor, no se puede "volver atrás" y dejar la app viva sin UI (zombi). Se avisa con
    /// un MessageBox y se sale normalmente; el usuario la vuelve a abrir a mano.
    /// </summary>
    public static async Task RestartAppAsync()
    {
        var app = Current as App;
        if (app == null || _restarting) return;
        _restarting = true;

        // Todo este tramo está protegido: pase lo que pase se continúa hacia Process.Start y
        // ExitApp, para no dejar la app medio cerrada con _restarting en true.
        try
        {
            SettingsService.FlushPending();
            HistoryStore.Flush();

            // La espera se crea ANTES de cerrar paneles para no perder el evento de salida.
            var browserExit = WebViewEnvironment.WaitForBrowserExitAsync(TimeSpan.FromSeconds(5));

            // Monitor.Dispose → OverlayManager.Dispose → ForceClose de TODOS los AppHostWindow
            // (visibles, ocultos y precargados), que destruye sus WebView2.
            app.CloseOverlaysAndInput();

            try { await browserExit; } catch { /* solo es una espera con timeout */ }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[QuickPanel] RestartApp: fallo al cerrar paneles: {ex}");
        }

        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--restarted") { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            _restarting = false;
            System.Diagnostics.Debug.WriteLine($"[QuickPanel] RestartApp falló: {ex}");
            System.Windows.MessageBox.Show(Loc.T("App_RestartFailed"),
                "QuickPanel", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
        app.ExitApp();
    }

    /// <summary>Libera hotkeys, monitor (y sus paneles) y bandeja. Idempotente.</summary>
    private void CloseOverlaysAndInput()
    {
        var hotkeys = _hotkeys; _hotkeys = null;
        var monitor = _monitor; _monitor = null;
        var tray = _tray; _tray = null;
        // Cada liberación va aislada: si una falla, las demás se ejecutan igual.
        try { hotkeys?.Dispose(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[QuickPanel] Dispose hotkeys: {ex}"); }
        try { monitor?.Dispose(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[QuickPanel] Dispose monitor: {ex}"); }
        try { if (tray != null) { tray.Visible = false; tray.Dispose(); } }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[QuickPanel] Dispose tray: {ex}"); }
    }

    /// <summary>Libera el mutex de instancia única (hilo de UI, el mismo que lo adquirió).</summary>
    private static void ReleaseInstanceMutex()
    {
        if (!_ownsMutex) return;
        try { _mutex?.ReleaseMutex(); } catch { }
        _ownsMutex = false;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new System.Threading.Mutex(true, "QuickPanel_SingleInstance", out bool isNew);
        if (!isNew && e.Args.Any(a => string.Equals(a, "--restarted", StringComparison.OrdinalIgnoreCase)))
        {
            // Reinicio desde Configuración: la instancia vieja todavía está cerrándose, esperarla.
            // 20 s es una red de seguridad: la vieja libera el mutex apenas empieza a salir.
            try { isNew = _mutex.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (System.Threading.AbandonedMutexException) { isNew = true; } // se adquirió igual
            if (!isNew)
            {
                System.Windows.MessageBox.Show(Loc.T("App_RestartFailed"),
                    "QuickPanel", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                Shutdown();
                return;
            }
        }
        if (!isNew) { Shutdown(); return; }
        _ownsMutex = true;

        // Idioma: autodetección temprana para que el aviso de WebView2 salga en el
        // idioma del sistema. Tras cargar settings se re-aplica la preferencia guardada.
        Loc.Init(null);

        // Sin WebView2 la app no puede mostrar paneles: abortar con aviso.
        if (!Services.WebView2Check.EnsureAvailable()) { Shutdown(); return; }

        SettingsService.Load();
        HistoryStore.Load(); // migra el historial viejo de settings.json si hace falta
        Loc.Init(SettingsService.Current.Language);
        ThemeService.Apply(SettingsService.Current.SeedColor, SettingsService.Current.ThemeMode);
        // Sincroniza solo si difiere: no re-escribe la clave/tarea en cada arranque
        // (evita pisar cambios externos / duplicar la entrada del instalador).
        // Fire-and-forget: no bloquea el arranque esperando a WinRT/registro.
        _ = StartupService.SyncFromPreferenceAsync(SettingsService.Current.RunAtStartup);

        SetupTray();

        // Borra restos de descargas temporales de sesiones anteriores.
        _ = System.Threading.Tasks.Task.Run(Services.Downloads.LoopbackFileServer.CleanupStale);

        DispatcherUnhandledException += OnUnhandledException;

        _monitor = new EdgeWindowMonitor();
        _hotkeys = new HotkeyService(_monitor);

        // Precalentamiento: con la precarga activa (y sin Modo Lite) se crea el entorno
        // compartido de WebView2 en cuanto la app queda ociosa, así los procesos de
        // navegador y GPU ya están levantados en el primer clic.
        if (SettingsService.Current.PreloadPanels && !SettingsService.Current.LiteMode)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                try { await WebViewEnvironment.GetAsync(); }
                catch { /* solo optimización: el primer panel lo reintenta */ }
            }));
        }

        // Cloud Sync: refresca desde la nube al arrancar y activa el modo automático elegido.
        // Con "Solo manual" no se sincroniza nada solo, tampoco al arrancar: únicamente
        // con los botones de Configuración.
        if (Services.CloudSync.CloudSyncService.IsLinked)
        {
            Services.CloudSync.CloudSyncService.SyncedInBackground += OnBackgroundSynced;
            bool manualOnly = SettingsService.Current.SyncInterval
                              == Services.CloudSync.SyncInterval.ManualOnly;
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                if (!manualOnly) await Services.CloudSync.CloudSyncService.SyncAsync();
                Services.CloudSync.CloudSyncService.StartAutoSync();
            });
        }

        // En modo escritorio el navegador no importa: la app funciona igual sin uno compatible.
        bool desktop = SettingsService.Current.AnchorMode == Models.AnchorMode.Desktop;
        if (!_monitor.HasCompatibleBrowser && !desktop)
        {
            System.Windows.MessageBox.Show(
                Loc.T("App_ChangeBrowser"),
                "QuickPanel", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
        else
        {
            // Solo si hay navegador compatible: no tiene sentido pedir una reseña de una
            // app que el usuario ni siquiera puede usar todavía.
            Services.ReviewPromptService.CheckOnStartup();
        }
    }

    /// <summary>Re-registra los hotkeys tras cambios en Configuración / Administrar apps.</summary>
    public static void ReloadHotkeys() =>
        (Current as App)?._hotkeys?.Reload();

    /// <summary>Re-ancla los paneles abiertos en todas las ventanas de Edge
    /// (ej. tras cambiar el tamaño S/M/L en Configuración).</summary>
    public static void ReanchorAllPanels() =>
        (Current as App)?._monitor?.ReanchorAllPanels();

    /// <summary>Redibuja la lista de apps de todos los docks/menús abiertos (tras reordenar,
    /// editar, agregar o quitar apps), en todas las ventanas de navegador.</summary>
    public static void RefreshAppLists() =>
        (Current as App)?._monitor?.RefreshAppLists();

    /// <summary>Reaplica el layout de todos los docks (tras cambiar su tamaño).</summary>
    public static void RefreshDockLayouts() =>
        (Current as App)?._monitor?.RefreshDockLayouts();

    /// <summary>Cierra (destruye) el panel de una app en todas las ventanas de navegador.
    /// Usado al cambiarle la URL: se vuelve a crear con la nueva al abrirla.</summary>
    public static void CloseAppPanels(string appId) =>
        (Current as App)?._monitor?.CloseAppPanels(appId);

    /// <summary>Overlay activo (ventana de navegador en foco, o monitor bajo el cursor en
    /// modo escritorio). Null si no hay ninguno.</summary>
    public static Core.OverlayManager? ActiveOverlay =>
        (Current as App)?._monitor?.ActiveOverlay;

    /// <summary>Recrea los overlays (ej. tras cambiar el modo de menú en Configuración).</summary>
    public static void RebuildOverlays() =>
        (Current as App)?._monitor?.RebuildOverlays();

    private void SetupTray()
    {
        System.Drawing.Icon icon;
        try
        {
            var path = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico");
            icon = System.IO.File.Exists(path)
                ? new System.Drawing.Icon(path)
                : System.Drawing.SystemIcons.Application;
        }
        catch { icon = System.Drawing.SystemIcons.Application; }

        _tray = new WinForms.NotifyIcon
        {
            Icon    = icon,
            Visible = true,
            Text    = "QuickPanel"
        };

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(Loc.T("Tray_Settings"), null, (_, _) =>
        {
            var win = new Settings.SettingsWindow(null);
            win.Show();
        });
        // Solo con QUICKPANEL_DEBUG=1: prueba visual de los toasts (uno por tipo). Como el
        // máximo apilado es 3, el primero se cierra al llegar el cuarto: es lo esperado.
        if (DebugLog.Enabled)
        {
            menu.Items.Add(Loc.T("Tray_TestToasts"), null, (_, _) =>
            {
                string Sample(ToastKind k) => string.Format(Loc.T("Debug_ToastSample"), k);
                ToastService.Show(ToastKind.Info, Sample(ToastKind.Info), Loc.T("Debug_ToastLongMessage"));
                ToastService.Show(ToastKind.Success, Sample(ToastKind.Success), null, null,
                    Loc.T("Debug_ToastAction"),
                    () => ToastService.Show(ToastKind.Info, Sample(ToastKind.Info)));
                ToastService.Show(ToastKind.Warning, Sample(ToastKind.Warning));
                ToastService.Show(ToastKind.Error, Sample(ToastKind.Error));
            });
            // Prueba del rebote de descargas: archivo de 2 MB en la carpeta temporal, abierto
            // en el navegador por defecto (hwnd Zero).
            menu.Items.Add(Loc.T("Tray_TestDownload"), null, (_, _) =>
            {
                try
                {
                    var dir = System.IO.Path.Combine(Services.Downloads.LoopbackFileServer.TempRoot, Guid.NewGuid().ToString("N"));
                    System.IO.Directory.CreateDirectory(dir);
                    var file = System.IO.Path.Combine(dir, "quickpanel-prueba.bin");
                    using (var fs = new System.IO.FileStream(file, System.IO.FileMode.Create, System.IO.FileAccess.Write))
                    {
                        var buf = new byte[64 * 1024];
                        Random.Shared.NextBytes(buf);
                        for (int i = 0; i < 32; i++) fs.Write(buf, 0, buf.Length);
                    }
                    _ = Services.Downloads.DownloadBridge.ReboundAsync(file, "quickpanel-prueba.bin", "application/octet-stream", IntPtr.Zero);
                }
                catch { }
            });
        }
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(Loc.T("Tray_Exit"), null, (_, _) => ExitApp());
        _tray.ContextMenuStrip = menu;
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        System.Diagnostics.Debug.WriteLine($"[QuickPanel] {e.Exception}");
        e.Handled = true;
    }

    private void ExitApp()
    {
        SettingsService.FlushPending();
        HistoryStore.Flush();
        CloseOverlaysAndInput();
        Services.Downloads.LoopbackFileServer.Shutdown();
        Shutdown();
    }

    /// <summary>Un sync automático (intervalo/inicio) trajo cambios: reaplica tema y reancla paneles.</summary>
    private void OnBackgroundSynced() => Dispatcher.Invoke(() =>
    {
        ThemeService.Apply(SettingsService.Current.SeedColor, SettingsService.Current.ThemeMode);
        ReanchorAllPanels();
    });

    protected override void OnExit(ExitEventArgs e)
    {
        // Primero volcar el guardado diferido, así el sync al cerrar sube el último cambio.
        SettingsService.FlushPending();
        HistoryStore.Flush();

        // Cancela el debounce de Realtime para que no dispare en paralelo con el sync al cerrar.
        Services.CloudSync.CloudSyncService.StopAutoSync();

        if (_restarting)
        {
            // Reinicio: la instancia nueva sincroniza al arrancar (salvo "Solo manual"), así que
            // no se pierde nada. Se libera el mutex YA (mismo hilo que lo adquirió, para que no
            // llegue "abandonado") antes de la limpieza que pueda tardar.
            ReleaseInstanceMutex();
        }
        else
        {
            // Si el intervalo es "al cerrar" o Realtime y hay cambios pendientes, subir antes de salir.
            try
            {
                // Se corre en el pool para que el código de los providers no capture el contexto
                // del hilo de UI, que está bloqueado en este Wait.
                Task.Run(() => Services.CloudSync.CloudSyncService.SyncOnCloseAsync())
                    .Wait(TimeSpan.FromSeconds(10));
            }
            catch { /* no bloquear el cierre por un fallo de red */ }
        }

        // Idempotente: cubre el StartAutoSync() del sync de arranque si terminó durante la espera
        // de arriba y volvió a armar timers/suscripción.
        Services.CloudSync.CloudSyncService.StopAutoSync();

        CloseOverlaysAndInput();
        Services.Downloads.LoopbackFileServer.Shutdown();
        // Salida normal: liberar el mutex explícitamente (mismo hilo que lo adquirió).
        ReleaseInstanceMutex();
        base.OnExit(e);
    }
}
