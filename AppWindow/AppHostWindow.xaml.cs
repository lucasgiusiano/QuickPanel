using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using QuickPanel.Core;
using QuickPanel.Models;
using QuickPanel.Services;

namespace QuickPanel.AppWindow;

public partial class AppHostWindow : Window
{
    private readonly AppEntry _app;
    private readonly IntPtr _edgeHwnd;
    private PanelSide _side;
    private readonly double _originRelY;
    private readonly Func<double, PanelGeometry.Rect> _computeBounds; // width -> geometría
    private readonly Func<double> _maxWidth;
    private readonly Func<bool> _isAnchorAlive;
    private bool _forceClose;
    private bool _pinned;

    // ── Animación de apertura ──
    // El panel carga "encubierto" (DWM cloak: mostrado pero sin componerse) mientras una
    // ventana doble anima su apertura encima; al terminar, se descubre.
    private readonly bool _startCloaked;
    private bool _cloaked;
    private readonly TaskCompletionSource<bool> _firstContent = new();
    private System.Windows.Threading.DispatcherTimer? _previewTimer;
    private bool _preloading;
    private bool _everShown;
    private System.Windows.Threading.DispatcherTimer? _preloadTimer;
    private System.Windows.Threading.DispatcherTimer? _preloadHideTimer;

    /// <summary>El panel está en precarga (encubierto, sin que el usuario lo haya abierto).</summary>
    public bool IsPreloading => _preloading;

    /// <summary>Se completa cuando termina la primera navegación (true) o el panel se cierra/falla (false).</summary>
    public Task<bool> FirstContent => _firstContent.Task;

    /// <summary>El panel se cerró (destruido).</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Visible de verdad para el usuario (mostrado, no oculto ni encubierto).</summary>
    public bool IsShownToUser => IsVisible && !_hidden && !_cloaked;

    /// <summary>Id de la app que hostea esta ventana.</summary>
    public string AppId => _app.Id;

    /// <summary>Si la app está fijada (Modo Lite no la suspende ni la cierra por el límite LRU).</summary>
    public bool KeepAlive => _app.KeepAlive;

    /// <summary>Cantidad de no leídos detectada en el título (0 si no hay).</summary>
    public int Unread { get; private set; }

    /// <summary>Se dispara cuando cambia el conteo de no leídos.</summary>
    public event Action<AppHostWindow>? UnreadChanged;

    /// <summary>Oculta el panel (invocado por hotkey).</summary>
    public void HideFromHotkey() => HidePanel("hotkey");

    public AppHostWindow(
        AppEntry app, IntPtr edgeHwnd, PanelSide side, double originRelY,
        Func<double, PanelGeometry.Rect> computeBounds, Func<double> maxWidth,
        Func<bool> isAnchorAlive, bool startCloaked = false)
    {
        _app = app;
        _startCloaked = startCloaked;
        _isAnchorAlive = isAnchorAlive;
        _edgeHwnd = edgeHwnd;
        _side = side;
        _originRelY = Math.Clamp(originRelY, 0.05, 0.95);
        _computeBounds = computeBounds;
        _maxWidth = maxWidth;
        InitializeComponent();

        TitleText.Text = app.Name;
        LoadIcon();
        ConfigureGripSide();
        UpdateSizeLock();
        UpdatePinButton();

        SourceInitialized += OnSourceInitialized;
        Closed += (_, _) =>
        {
            IsClosed = true;
            _previewTimer?.Stop();
            _preloadTimer?.Stop();
            _preloadHideTimer?.Stop();
            _firstCaptureTimer?.Stop();
            _retryTimer?.Stop();
            _netTimer?.Stop();
            // Evento estático: sin esto cada panel cerrado quedaría vivo para siempre.
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
            _firstContent.TrySetResult(false);
        };
        Loaded += async (_, _) =>
        {
            InitKeepAliveToggle();
            AnchorToEdge();
            await InitWebViewAsync();
            ForceWebViewRepaint();
        };
    }

    /// <summary>El toggle "Mantener activo" solo se muestra con el Modo Lite activo;
    /// refleja el estado guardado de la app.</summary>
    private void InitKeepAliveToggle()
    {
        TglKeepAlive.Visibility = SettingsService.Current.LiteMode
            ? Visibility.Visible : Visibility.Collapsed;
        TglKeepAlive.IsChecked = _app.KeepAlive;
    }

    private void TglKeepAlive_Click(object sender, RoutedEventArgs e)
    {
        _app.KeepAlive = TglKeepAlive.IsChecked == true;
        SettingsService.Save();
        // Si se acaba de activar, cancelar cualquier suspensión pendiente.
        if (_app.KeepAlive)
        {
            _suspendTimer?.Stop();
            ResumeIfSuspended();
        }
    }

    private void ConfigureGripSide()
    {
        if (_side == PanelSide.Right)
        {
            GripLeftCol.Width = new GridLength(6);
            GripLeft.Opacity = 1;
            RootHost.RenderTransformOrigin = new Point(1, _originRelY);
        }
        else
        {
            GripRightCol.Width = new GridLength(6);
            GripRight.Opacity = 1;
            RootHost.RenderTransformOrigin = new Point(0, _originRelY);
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (_edgeHwnd != IntPtr.Zero)
            Win32.SetWindowLongPtr(hwnd, Win32.GWLP_HWNDPARENT, _edgeHwnd);

        // TOOLWINDOW evita que la ventana minimizada aparezca como recuadro
        // en la esquina inferior izquierda (estilo Windows clásico).
        var ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE,
            new IntPtr(ex | Win32.WS_EX_TOOLWINDOW));

        // Esquinas redondeadas (Windows 11+; no-op silencioso en Windows 10, donde
        // DwmSetWindowAttribute simplemente ignora el atributo). AllowsTransparency
        // está en False (lo pide WebView2), así que el redondeo real de la ventana
        // solo puede venir de DWM, no de un CornerRadius en XAML.
        int corner = Win32.DWMWCP_ROUND;
        Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        // Windows dibuja por su cuenta un borde de 1px alrededor de la ventana (viene
        // junto con el redondeo de DWM). Se ve como una línea gris fina contra el
        // navegador; DWMWA_COLOR_NONE lo saca.
        int borderColor = unchecked((int)Win32.DWMWA_COLOR_NONE);
        Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));

        // Animación de apertura: encubrir antes del primer frame para que no parpadee.
        if (_startCloaked) SetCloaked(true);
    }

    private void SetCloaked(bool cloaked)
    {
        _cloaked = cloaked;
        Win32.SetCloak(new WindowInteropHelper(this).Handle, cloaked);
    }

    /// <summary>
    /// Precarga: muestra el panel encubierto y sin activarlo, en su rect final (la SPA carga
    /// con el viewport correcto). Al terminar la primera navegación se oculta solo
    /// (FinishPreload). Si nadie lo abre en 90 s, se cierra para liberar memoria.
    /// </summary>
    public void BeginPreload()
    {
        _preloading = true;
        ShowActivated = false;
        SetCloaked(true); // si el HWND aún no existe, SetCloak lo ignora y OnSourceInitialized encubre por startCloaked
        Show();
        AnchorToEdge();
        // Sin Activate(), sin Topmost, sin ForceWebViewRepaint: no debe robar el foco.
        _preloadTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(90) };
        _preloadTimer.Tick -= OnPreloadTimeout;
        _preloadTimer.Tick += OnPreloadTimeout;
        _preloadTimer.Start();
    }

    private void OnPreloadTimeout(object? s, EventArgs e)
    {
        _preloadTimer?.Stop();
        if (!_everShown && !IsClosed) ForceClose();
    }

    /// <summary>
    /// Terminó la primera navegación de la precarga. No se oculta de inmediato: las SPA
    /// (WhatsApp, Gmail) siguen cargando después de NavigationCompleted y, ocultas, quedan
    /// frenadas. Se espera 3 s con el panel encubierto y recién entonces se oculta
    /// (el timer de 90 s sigue corriendo). Mientras tanto _preloading sigue true.
    /// </summary>
    private void FinishPreload()
    {
        if (!_preloading) return;
        _preloadHideTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _preloadHideTimer.Tick -= OnPreloadHideTick;
        _preloadHideTimer.Tick += OnPreloadHideTick;
        _preloadHideTimer.Stop();
        _preloadHideTimer.Start();
    }

    private void OnPreloadHideTick(object? s, EventArgs e)
    {
        _preloadHideTimer?.Stop(); // un solo disparo
        if (!_preloading || IsClosed) return;
        _preloading = false;
        HidePanel("preload");
    }

    /// <summary>El usuario pidió abrir este panel: una precarga ya no debe cerrarse por falta de uso. No toca _preloading (eso lo hace quien lo muestra).</summary>
    public void MarkRequested()
    {
        _everShown = true;
        _preloadTimer?.Stop();
    }

    /// <summary>El usuario abrió el panel: deja de ser precarga y FinishPreload ya no lo oculta.</summary>
    private void TakeOverFromPreload()
    {
        _preloadHideTimer?.Stop(); // un clic durante la espera de 3 s toma el control: no ocultar después
        _preloading = false;
        _everShown = true;
        ShowActivated = true;
    }

    /// <summary>Marca de PerfLog.Now() del inicio de la apertura en curso (0 = sin medir). Solo diagnóstico.</summary>
    public long OpenStartTs { get; set; }

    /// <summary>Geometría que tendrá el panel al mostrarse (destino de la animación).</summary>
    public PanelGeometry.Rect TargetRect() => _computeBounds(EffectiveWidth);

    /// <summary>
    /// Muestra el panel encubierto: queda posicionado y cargando (si estaba suspendido se
    /// reanuda) pero sin verse, hasta <see cref="Reveal"/>. Lo usa la animación de apertura.
    /// </summary>
    public void ShowCloaked()
    {
        TakeOverFromPreload();
        _hidden = false;
        _suspendTimer?.Stop();
        ResumeIfSuspended();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        SetCloaked(true);
        Show();
        AnchorToEdge();
    }

    /// <summary>Descubre el panel debajo de la animación, antes de que termine (así al
    /// llegar ya está pintado, enfocado y usable). False si mientras tanto se ocultó o se
    /// cerró (la animación se descarta).</summary>
    public bool Reveal()
    {
        TakeOverFromPreload(); // antes del chequeo: un clic marca _everShown aunque falle
        if (IsClosed || _hidden) return false;
        if (DebugLog.Enabled) PerfLog.Since($"open {_app.Name} reveal", OpenStartTs);
        SetCloaked(false);
        AnchorToEdge();
        Activate();
        Topmost = true; Topmost = false;
        ForceWebViewRepaint();
        StartPreviewCapture();
        // El panel ya cargó: no habrá un NavigationCompleted "de apertura" y la marca inflaría
        // la próxima navegación (solo diagnóstico).
        if (_firstContent.Task.IsCompleted) OpenStartTs = 0;
        return true;
    }

    // ── Capturas para la animación ──

    /// <summary>
    /// Mientras el panel está a la vista, captura su contenido cada pocos segundos (y poco
    /// después de la primera carga). Así, al volver a abrirlo —en esta u otra ventana— la
    /// animación muestra cómo estaba en vez de un genérico. Capturar al ocultar no sirve:
    /// habría que demorar el ocultado hasta que termine la captura.
    /// </summary>
    private void StartPreviewCapture()
    {
        if (SettingsService.Current.PanelAnimation == PanelAnimation.Off) return;
        _previewTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _previewTimer.Tick -= OnPreviewTick;
        _previewTimer.Tick += OnPreviewTick;
        _previewTimer.Start();
        if (_firstContent.Task.IsCompleted) ScheduleFirstCapture();
    }

    private System.Windows.Threading.DispatcherTimer? _firstCaptureTimer;

    /// <summary>Programa la primera captura (2.5 s: las web apps siguen pintando tras cargar).
    /// Solo mientras no haya ninguna captura; reiniciable. Hilo de UI.</summary>
    private void ScheduleFirstCapture()
    {
        if (IsClosed || _lastCaptureUtc != DateTime.MinValue) return;
        if (_firstCaptureTimer == null)
        {
            _firstCaptureTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _firstCaptureTimer.Tick += async (_, _) => { _firstCaptureTimer.Stop(); await CapturePreviewAsync(); };
        }
        _firstCaptureTimer.Stop();
        _firstCaptureTimer.Start();
    }

    // ── Reintentos de carga y recuperación de fallas ──

    private static readonly TimeSpan[] RetryDelays =
    {
        TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)
    };
    private bool _retryOnResume; // reintento pendiente porque el panel estaba suspendido
    // La última falla relevante fue de red (reseteada por un éxito). Distinta de _lastNavOk,
    // que solo gobierna capturas: acá evita recargar durante la carga inicial o ante errores no-de-red.
    private bool _netFailed;
    private int _retryCount; // solo un éxito de navegación (o volver la red) lo reinicia: tope real, sin bucle
    private System.Windows.Threading.DispatcherTimer? _retryTimer;
    private System.Windows.Threading.DispatcherTimer? _netTimer;
    private CoreWebView2Environment? _webEnv; // el usado por este panel (para ResetAsync si muere el browser)
    private readonly Queue<DateTime> _renderCrashes = new();

    /// <summary>Errores de red que justifican reintentar. ConnectionAborted queda afuera
    /// (llegan así los mailto:/tel:) y OperationCanceled también (lo cancela NavigationStarting).</summary>
    private static bool IsRetryableNetError(CoreWebView2WebErrorStatus st) =>
        st is CoreWebView2WebErrorStatus.ServerUnreachable
            or CoreWebView2WebErrorStatus.Timeout
            or CoreWebView2WebErrorStatus.ConnectionReset
            or CoreWebView2WebErrorStatus.Disconnected
            or CoreWebView2WebErrorStatus.CannotConnect
            or CoreWebView2WebErrorStatus.HostNameNotResolved;

    private void ScheduleRetry()
    {
        if (IsClosed || _retryCount >= RetryDelays.Length) return;
        if (_retryTimer?.IsEnabled == true) return;

        if (_retryTimer == null)
        {
            _retryTimer = new System.Windows.Threading.DispatcherTimer();
            _retryTimer.Tick += (_, _) =>
            {
                _retryTimer.Stop();
                if (IsClosed) return;
                RetryNavigation();
            };
        }
        _retryTimer.Interval = RetryDelays[_retryCount++];
        _retryTimer.Start();
    }

    /// <summary>Reintenta la carga: si nunca hubo página navega a la URL de la app, si no recarga.</summary>
    private void RetryNavigation()
    {
        if (IsClosed) return;
        // Suspendido (Modo Lite): Navigate/Reload reanudan solos y romperían el ahorro;
        // se pospone hasta ResumeIfSuspended.
        if (_suspended) { _retryOnResume = true; return; }
        try
        {
            // Dentro del try: el getter puede lanzar tras un crash o dispose del WebView.
            if (Web.CoreWebView2 == null) return;
            var src = Web.CoreWebView2.Source;
            if (string.IsNullOrEmpty(src) || src == "about:blank") Web.CoreWebView2.Navigate(_app.Url);
            else Web.CoreWebView2.Reload();
        }
        catch { /* el WebView puede estar muriendo: ProcessFailed se ocupa */ }
    }

    // Llega en un hilo del sistema.
    private void OnNetworkAvailabilityChanged(object? sender, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e)
    {
        if (!e.IsAvailable) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (IsClosed || !_netFailed) return;
            if (_netTimer == null)
            {
                // Pequeña espera: al volver la red, DNS/adaptador tardan un instante en estar listos.
                _netTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _netTimer.Tick += (_, _) =>
                {
                    _netTimer.Stop();
                    if (IsClosed || !_netFailed) return;
                    _retryCount = 0;
                    _retryTimer?.Stop();
                    RetryNavigation();
                };
            }
            _netTimer.Stop();
            _netTimer.Start();
        });
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        switch (e.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            {
                if (IsClosed) return;
                var now = DateTime.UtcNow;
                while (_renderCrashes.Count > 0 && now - _renderCrashes.Peek() > TimeSpan.FromMinutes(1))
                    _renderCrashes.Dequeue();

                if (_renderCrashes.Count < 3)
                {
                    _renderCrashes.Enqueue(now);
                    if (DebugLog.Enabled) DebugLog.Write($"Render process exited ({_app.Name}): recargando.");
                    Dispatcher.BeginInvoke(RetryNavigation);
                }
                else
                {
                    if (DebugLog.Enabled) DebugLog.Write($"Render process exited ({_app.Name}): demasiados cierres seguidos, no se recarga.");
                }
                break;
            }
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                if (DebugLog.Enabled) DebugLog.Write($"Render process unresponsive ({_app.Name}).");
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
            {
                if (DebugLog.Enabled) DebugLog.Write($"Browser process exited ({_app.Name}): se cierra el panel.");
                var env = _webEnv;
                if (env != null) _ = WebViewEnvironment.ResetAsync(env);
                // Diferido: no disponer el WebView dentro de su propio evento.
                Dispatcher.BeginInvoke(() => { if (!IsClosed) ForceClose(); });
                break;
            }
        }
    }

    private async void OnPreviewTick(object? sender, EventArgs e) => await CapturePreviewAsync();

    // Captura en curso (evita solapar dos) y última captura exitosa (límite de frecuencia).
    private bool _capturing;
    private DateTime _lastCaptureUtc = DateTime.MinValue;
    // La última navegación terminó bien: no se captura una página de error.
    private bool _lastNavOk;

    private async Task CapturePreviewAsync()
    {
        if (IsClosed || _capturing || !IsShownToUser || !IsActive || _suspended || !_lastNavOk
            || Web.CoreWebView2 == null
            || DateTime.UtcNow - _lastCaptureUtc < TimeSpan.FromSeconds(20)) return;

        _capturing = true;
        try
        {
            // Captura en el hilo de UI (lo exige WebView2); solo la decodificación va aparte.
            using var ms = new MemoryStream();
            await Web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
            var bytes = ms.ToArray();
            if (bytes.Length == 0) return;

            // Leído en el hilo de UI: el Task.Run no debe tocar objetos WPF de la ventana.
            // Píxeles físicos (DIPs x escala del monitor) para que la vista previa se vea nítida
            // con escalado de pantalla; cuesta más memoria por captura.
            int decodeW = (int)Math.Round((ActualWidth > 0 ? ActualWidth : Width)
                                          * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);

            var img = await Task.Run(() =>
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.StreamSource = new MemoryStream(bytes);
                if (decodeW > 0) b.DecodePixelWidth = decodeW;
                b.EndInit();
                b.Freeze();
                return b;
            });

            if (IsClosed) return;
            PanelPreviewCache.Set(_app.Id, img);
            _lastCaptureUtc = DateTime.UtcNow;
        }
        catch { /* navegando / sin contenido todavía: se reintenta en el próximo tick */ }
        finally { _capturing = false; }
    }

    /// <summary>
    /// Ancho efectivo: el propio de la app si está desvinculada, si no el estándar
    /// de Configuración. Un solo lugar decide, así que cambiar el estándar reacomoda
    /// las apps vinculadas y deja quietas a las que tienen tamaño propio.
    /// </summary>
    private double EffectiveWidth => EffectiveWidthFor(_app);

    /// <summary>Mismo cálculo, sin instancia: la animación de apertura necesita el destino
    /// del panel antes de crearlo.</summary>
    public static double EffectiveWidthFor(AppEntry app) =>
        Math.Max(PanelGeometry.MinPanel,
            app.HasCustomWidth ? app.CustomWidth : SettingsService.Current.PanelWidth);

    public void AnchorToEdge()
    {
        // _edgeHwnd es Zero en modo escritorio: el ancla es el monitor.
        if (!_isAnchorAlive()) return;
        double w = EffectiveWidth;
        var g = _computeBounds(w);
        Width = g.Width;
        Height = g.Height;
        Left = g.Left;
        Top = g.Top;
    }

    public void Reanchor()
    {
        if (_hidden) return;
        AnchorToEdge();
    }

    // ── Resize de un solo lado (borde fijo = lado del menú) ──

    private void GripLeft_DragDelta(object sender, DragDeltaEventArgs e)
    {
        double newW = Width - e.HorizontalChange;
        Apply(newW, anchorRight: Left + Width);
    }

    private void GripRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        double newW = Width + e.HorizontalChange;
        Apply(newW, anchorLeft: Left);
    }

    private void Apply(double newW, double? anchorRight = null, double? anchorLeft = null)
    {
        double maxW = _maxWidth();
        newW = Math.Clamp(newW, PanelGeometry.MinPanel, maxW);

        if (anchorRight is { } ar) Left = ar - newW;
        else if (anchorLeft is { } al) Left = al;

        Width = newW;

        // Redimensionar a mano DESVINCULA esta app del tamaño estándar: el ancho pasa a
        // vivir en la AppEntry, no en la config global. Así mover el grip de Gemini no
        // reescala WhatsApp ni los paneles que se abran después.
        bool wasLinked = !_app.HasCustomWidth;
        _app.CustomWidth    = newW;
        _app.UseCustomWidth = true;
        SettingsService.TouchItem(_app.Id);
        SettingsService.SaveSoon(); // se llama en cada DragDelta: coalescer la escritura

        if (wasLinked) UpdateSizeLock();
    }

    // ── Vínculo con el tamaño estándar ──

    /// <summary>Refleja en el botón si esta app sigue el tamaño estándar o tiene el suyo.</summary>
    private void UpdateSizeLock()
    {
        bool custom = _app.HasCustomWidth;

        LockShackleClosed.Visibility = custom ? Visibility.Collapsed : Visibility.Visible;
        LockShackleOpen.Visibility   = custom ? Visibility.Visible   : Visibility.Collapsed;

        // SetResourceReference (y no FindResource) para que el brush siga vivo si
        // ThemeService reemplaza la paleta en caliente.
        LockBody.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty,
            custom ? "Md3Error" : "Md3OnSurfaceVariant");

        // Tres estados: usando tamaño propio / en el estándar con uno guardado para volver /
        // en el estándar sin nada guardado (el click no hace nada).
        BtnSizeLock.ToolTip = Loc.T(
            custom                      ? "AppHost_SizeCustom"
            : _app.CanRestoreCustomWidth ? "AppHost_SizeLinkedRestore"
                                         : "AppHost_SizeLinked");
    }

    /// <summary>
    /// Alterna entre el tamaño estándar y el propio. El ancho personalizado NO se borra al
    /// volver al estándar: queda guardado en la AppEntry, así que un segundo click lo restaura.
    /// Sin ancho propio guardado no hay nada que alternar.
    /// </summary>
    private void BtnSizeLock_Click(object sender, RoutedEventArgs e)
    {
        if (_app.HasCustomWidth)                 _app.UseCustomWidth = false; // → estándar
        else if (_app.CanRestoreCustomWidth)     _app.UseCustomWidth = true;  // → propio guardado
        else                                     return;                      // nada que hacer

        SettingsService.TouchItem(_app.Id);
        SettingsService.Save();

        UpdateSizeLock();
        AnchorToEdge();
    }

    // ── Fijar panel (no autoocultar al perder foco) ──

    /// <summary>Refleja en el botón si el panel está fijado: pin recto con la cabeza
    /// en rojo cuando está fijado, inclinado y gris cuando no (mismo lenguaje que el
    /// candado, que también usa Md3Error para señalar el estado no-default).</summary>
    private void UpdatePinButton()
    {
        PinRotate.Angle = _pinned ? 0 : -38;
        PinHead.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,
            _pinned ? "Md3Error" : "Md3OnSurfaceVariant");

        BtnPin.ToolTip = Loc.T(_pinned ? "AppHost_Pinned" : "AppHost_Pin");
    }

    /// <summary>
    /// Alterna el fijado. Solo afecta al autooculte de OnDeactivated() (cambio de
    /// ventana/monitor); minimizar, cerrar y el hotkey de ocultar siguen intactos.
    /// </summary>
    private void BtnPin_Click(object sender, RoutedEventArgs e)
    {
        _pinned = !_pinned;
        UpdatePinButton();
    }

    private async Task InitWebViewAsync()
    {
        try
        {
            // Environment COMPARTIDO entre todos los paneles: los procesos base de
            // Chromium (GPU, red, storage…) se comparten en vez de duplicarse por app.
            // El aislamiento de sesión se logra con un perfil nombrado por app.
            var env = await WebViewEnvironment.GetAsync();
            if (IsClosed) return; // el panel se cerró mientras se creaba el environment
            _webEnv = env;

            var controllerOptions = env.CreateCoreWebView2ControllerOptions();
            controllerOptions.ProfileName = WebViewEnvironment.ProfileNameFor(_app.Id);
            controllerOptions.IsInPrivateModeEnabled = false;

            await Web.EnsureCoreWebView2Async(env, controllerOptions);
            if (IsClosed) return;

            // Primero de todo, antes de cualquier otro await: fallas de procesos de WebView2
            // (render caído, browser muerto).
            Web.CoreWebView2.ProcessFailed += OnProcessFailed;

            var s = Web.CoreWebView2.Settings;
            s.AreDefaultContextMenusEnabled = true;
            s.IsStatusBarEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = true;
            // En modo Lite se apaga autofill/autosave: corren servicios en background.
            bool lite = SettingsService.Current.LiteMode;
            s.IsGeneralAutofillEnabled = !lite;
            s.IsPasswordAutosaveEnabled = !lite;

            Web.CoreWebView2.NewWindowRequested += OnNewWindowRequested;

            // Descargas del panel: se bajan a una carpeta temporal y se rebotan al navegador
            // anfitrión (no hace nada en modo escritorio ni con el ajuste apagado).
            Web.CoreWebView2.DownloadStarting += (_, ev) =>
                Services.Downloads.DownloadBridge.OnDownloadStarting(ev, _app, _edgeHwnd);

            // Navegación de nivel superior a OTRO dominio → al navegador.
            // La navegación interna de la propia app se mantiene en el panel.
            Web.CoreWebView2.NavigationStarting += (_, ev) =>
            {
                if (ev.IsRedirected) return;          // no interceptar redirects internos
                if (!IsTopLevel(ev)) return;          // solo navegación principal
                if (IsSameApp(ev.Uri)) return;        // mismo dominio: queda en el panel

                ev.Cancel = true;
                OpenInBrowser(ev.Uri);
            };

            Web.CoreWebView2.DocumentTitleChanged += (_, _) =>
            {
                var t = Web.CoreWebView2.DocumentTitle;
                if (!string.IsNullOrWhiteSpace(t)) TitleText.Text = t;
                UpdateUnread(t);
            };

            // Si el favicon todavía no estaba cacheado, IconCache lo reintenta en
            // segundo plano; esto refresca el ícono de la barra de título cuando llegue.
            IconCache.IconUpdated += OnIconUpdated;

            // Historial: registrar cada navegación de nivel superior.
            Web.CoreWebView2.SourceChanged += (_, _) =>
            {
                RecordHistory(Web.CoreWebView2.Source);
            };

            // WhatsApp Web invalida la sesión si el almacenamiento no es "persistente".
            // Pedimos persistencia explícita en cada documento que carga.
            await Web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                "if (navigator.storage && navigator.storage.persist) { navigator.storage.persist(); }");

            // Zoom persistente por app: aplicar el guardado y recordar cambios del usuario.
            Web.ZoomFactor = _app.ZoomFactor <= 0 ? 1.0 : _app.ZoomFactor;
            Web.ZoomFactorChanged += (_, _) =>
            {
                // El set inicial de Web.ZoomFactor también puede disparar el evento.
                if (_app.ZoomFactor == Web.ZoomFactor) return;
                _app.ZoomFactor = Web.ZoomFactor;
                SettingsService.SaveSoon();
            };

            // Primera carga: habilita el final de la animación de apertura y toma la primera
            // captura un momento después (las web apps siguen pintando tras cargar).
            Web.CoreWebView2.NavigationCompleted += (_, e) =>
            {
                // OperationCanceled: el propio NavigationStarting cancela las navegaciones a otro
                // dominio; ConnectionAborted: los esquemas externos (mailto:/tel:/whatsapp:).
                // Ninguno rompe la página visible, así que no invalidan la captura.
                if (e.IsSuccess) _lastNavOk = true;
                else if (e.WebErrorStatus is not (CoreWebView2WebErrorStatus.OperationCanceled
                                                  or CoreWebView2WebErrorStatus.ConnectionAborted))
                    _lastNavOk = false;

                // Se completa aunque falle, para no trabar la animación de apertura.
                bool first = _firstContent.TrySetResult(true);
                if (first && _preloading) FinishPreload();
                if (OpenStartTs != 0)
                {
                    if (DebugLog.Enabled) PerfLog.Since($"open {_app.Name} first-navigation-completed", OpenStartTs);
                    OpenStartTs = 0; // solo el primero tras cada apertura
                }
                // También si la primera carga falló y una recarga posterior salió bien.
                if (first || (e.IsSuccess && _lastCaptureUtc == DateTime.MinValue))
                    ScheduleFirstCapture();

                // Reintentos ante fallas de red; un éxito reinicia el contador.
                if (e.IsSuccess) { _netFailed = false; _retryCount = 0; _retryTimer?.Stop(); }
                else if (IsRetryableNetError(e.WebErrorStatus)) { _netFailed = true; ScheduleRetry(); }
            };

            // Al volver la red, reintentar si la página quedó sin cargar. Estático: se
            // desuscribe en Closed/OnClosing.
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;

            Web.CoreWebView2.Navigate(_app.Url);
        }
        catch (Exception ex)
        {
            // E_ABORT: el panel se cerró (por la app que lo abrió, o por el usuario)
            // antes de que WebView2 terminara de inicializar. No es un error real —
            // asumimos que el panel simplemente no llegó a abrirse, sin avisar nada.
            _firstContent.TrySetResult(false);
            // Precarga fallida: cierre silencioso, sin MessageBox. Si el usuario ya pidió el panel
            // (MarkRequested => _everShown), que vea el error normal en vez de perder el clic.
            if (_preloading && !_everShown) { ForceClose(); return; }
            if ((uint)ex.HResult == 0x80004004) { ForceClose(); return; }
            if (IsClosed) return; // ya cerrado: no mostrar "WebView2 falló" por un panel que no existe

            MessageBox.Show(string.Format(Loc.T("AppHost_WebView2Failed"), ex.Message),
                "QuickPanel", MessageBoxButton.OK, MessageBoxImage.Error);
            ForceClose();
        }
    }

    private void LoadIcon()
    {
        try
        {
            // Caché primero (memoria o disco): si el favicon ya se descargó alguna vez,
            // acá está. TryGetCached no toca la red, así que no puede bloquear el hilo
            // de UI durante la construcción de la ventana.
            var cached = IconCache.TryGetCached(IconCache.KeyFor(_app));
            if (cached != null) { TitleIcon.Source = cached; return; }

            // Sin respaldo todavía: aproximado remoto, cargado de forma asíncrona por WPF.
            var url = string.IsNullOrEmpty(_app.Favicon) ? AppEntry.FaviconFor(_app.Url) : _app.Favicon;
            if (string.IsNullOrEmpty(url)) return;
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri(url);
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.EndInit();
            TitleIcon.Source = img;
        }
        catch { }
    }

    /// <summary>Refresca el ícono de la barra de título cuando un reintento en segundo
    /// plano de IconCache consigue el favicon después de todo.</summary>
    private void OnIconUpdated(string key)
    {
        if (key != IconCache.KeyFor(_app)) return;
        Dispatcher.BeginInvoke(() =>
        {
            var img = IconCache.TryGetCached(key);
            if (img != null) TitleIcon.Source = img;
        });
    }

    private bool _hidden;

    /// <summary>
    /// Actualiza el lado de anclaje (ej. tras mover el botón) y reconfigura el
    /// grip de resize. El reposicionamiento real lo hace AnchorToEdge en ShowAndFocus.
    /// </summary>
    public void UpdateSide(PanelSide side)
    {
        if (_side == side) return;
        _side = side;
        // Limpiar grips previos y reconfigurar para el nuevo lado.
        GripLeftCol.Width = new GridLength(0);
        GripRightCol.Width = new GridLength(0);
        GripLeft.Opacity = 0;
        GripRight.Opacity = 0;
        ConfigureGripSide();
    }

    public void ShowAndFocus()
    {
        TakeOverFromPreload();
        _hidden = false;
        _suspendTimer?.Stop();
        ResumeIfSuspended();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Opacity = 1;
        if (_cloaked) SetCloaked(false);
        StartPreviewCapture();

        // ORDEN CLAVE: mostrar primero, luego posicionar, luego forzar repintado.
        // Redimensionar la ventana mientras está oculta deja el WebView2 en blanco
        // (optimización interna que no re-renderiza hasta recibir foco/resize).
        Show();
        AnchorToEdge();
        Activate();
        Topmost = true; Topmost = false;
        ForceWebViewRepaint();
        // El panel ya cargó: no habrá un NavigationCompleted "de apertura" y la marca inflaría
        // la próxima navegación (solo diagnóstico).
        if (_firstContent.Task.IsCompleted) OpenStartTs = 0;
    }

    /// <summary>
    /// Oculta el panel con Hide() sin tocar tamaño/posición (reposicionar oculto
    /// es lo que deja el WebView en blanco). No destruye el WebView: conserva
    /// sesión y página en memoria.
    /// </summary>
    private void HidePanel(string reason = "?")
    {
        if (DebugLog.Enabled)
            DebugLog.Write($"HidePanel app={_app.Name} reason={reason} cursorFlags={Win32.GetCursorFlags()}");

        // Soltar cualquier captura de mouse y el foco de teclado antes de ocultar: un Hide()
        // con el mouse capturado por el panel es una de las sospechas del cursor que desaparece.
        // Solo lo propio: la captura puede estar en la HWND hija de WebView2 (IsChild la cubre)
        // y ClearFocus es global al hilo, así que solo si el foco está dentro de este panel.
        var hwnd = new WindowInteropHelper(this).Handle;
        var cap = Win32.GetCapture();
        if (cap != IntPtr.Zero && (cap == hwnd || Win32.IsChild(hwnd, cap))) Win32.ReleaseCapture();
        if (IsKeyboardFocusWithin) System.Windows.Input.Keyboard.ClearFocus();

        _hidden = true;
        _previewTimer?.Stop();
        _firstCaptureTimer?.Stop();
        Hide();
        // Si se ocultó a mitad de la animación de apertura, que no quede encubierto.
        if (_cloaked) SetCloaked(false);

        // Reposo ligero (sin Modo Lite): nivel de memoria Low, SIN suspender, para que el
        // panel siga recibiendo notificaciones. ResumeIfSuspended lo restaura al mostrarlo.
        if (SettingsService.Current.LowMemoryWhenHidden && !_app.KeepAlive && Web.CoreWebView2 != null)
        {
            try { Web.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; }
            catch { }
        }

        // Modo Lite: bajar memoria de inmediato y suspender tras unos segundos
        // (si el panel sigue oculto). Conserva sesión; reabrir lo reactiva.
        // Las apps marcadas "Mantener activo" quedan exentas (ej. música de fondo).
        if (SettingsService.Current.LiteMode && !_app.KeepAlive && Web.CoreWebView2 != null)
        {
            try { Web.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; }
            catch { }

            _suspendTimer ??= new System.Windows.Threading.DispatcherTimer
            { Interval = TimeSpan.FromSeconds(20) };
            _suspendTimer.Tick -= OnSuspendTick;
            _suspendTimer.Tick += OnSuspendTick;
            _suspendTimer.Start();
        }

        // El ocultado automático de una precarga no tiene que ver con el mouse del usuario:
        // mover el cursor acá podría mostrar el panel mientras escribe en otra app.
        if (reason != "preload") _ = CheckCursorAfterHideAsync();
    }

    /// <summary>Mitigación del cursor que desaparece tras ocultar el panel: si 60 ms después
    /// el cursor global está oculto, lo "empuja" 1 px y lo devuelve (fuerza a Windows a
    /// reevaluar el cursor) y registra el resultado. No usa ShowCursor. No toca objetos WPF
    /// salvo IsClosed.</summary>
    private async Task CheckCursorAfterHideAsync()
    {
        try
        {
            await Task.Delay(60);
            if (IsClosed) return;

            var flags = Win32.GetCursorFlags();
            if (flags == null)
            {
                if (DebugLog.Enabled) DebugLog.Write("GetCursorInfo falló tras Hide");
                return;
            }
            // Visible, o suprimido por táctil/lápiz: no es el bug, no tocar nada.
            if ((flags.Value & (Win32.CURSOR_SHOWING | Win32.CURSOR_SUPPRESSED)) != 0)
            {
                if (DebugLog.Enabled) DebugLog.Write($"cursor visible/suprimido tras Hide flags={flags}");
                return;
            }

            if (DebugLog.Enabled) DebugLog.Write("cursor oculto tras Hide: se empuja 1 px");
            if (Win32.GetCursorPos(out var p))
            {
                Win32.SetCursorPos(p.X + 1, p.Y);
                // Si no se movió (borde de pantalla o ClipCursor), probar hacia el otro lado.
                if (Win32.GetCursorPos(out var moved) && moved.X == p.X && moved.Y == p.Y)
                    Win32.SetCursorPos(p.X - 1, p.Y);
                Win32.SetCursorPos(p.X, p.Y);
                if (DebugLog.Enabled && Win32.GetCursorPos(out var fin))
                    DebugLog.Write($"cursor tras empujón pos=({fin.X},{fin.Y}) original=({p.X},{p.Y})");
            }

            await Task.Delay(240); // ≈300 ms en total desde el Hide
            if (IsClosed) return;
            if (DebugLog.Enabled) DebugLog.Write($"cursor tras empujón flags={Win32.GetCursorFlags()}");
        }
        catch { /* diagnóstico/mitigación: nunca debe romper el ocultado */ }
    }

    private System.Windows.Threading.DispatcherTimer? _suspendTimer;
    private bool _suspended;

    private async void OnSuspendTick(object? sender, EventArgs e)
    {
        _suspendTimer?.Stop();
        if (!_hidden || _suspended || Web.CoreWebView2 == null) return;
        try
        {
            bool ok = await Web.CoreWebView2.TrySuspendAsync();
            _suspended = ok;
        }
        catch { }
    }

    private void ResumeIfSuspended()
    {
        if (Web.CoreWebView2 == null) return;
        try
        {
            if (_suspended)
            {
                Web.CoreWebView2.Resume();
                _suspended = false;
                if (_retryOnResume)
                {
                    _retryOnResume = false;
                    if (_netFailed) RetryNavigation(); // solo si la última falla fue de red
                }
            }
            // Restaurar memoria a nivel normal al volver a usar el panel.
            Web.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        }
        catch { }
    }

    /// <summary>
    /// Fuerza a WebView2 a re-renderizar tras mostrar/posicionar la ventana.
    /// El control WPF no expone UpdateWindowPos, así que provocamos el repintado
    /// con un micro-cambio de layout que el motor sí detecta.
    /// </summary>
    private void ForceWebViewRepaint()
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            try
            {
                // Nudge de 1px: cambia el tamaño y lo restaura en el siguiente frame,
                // lo que dispara el re-render interno del WebView.
                var w = Width;
                Width = w - 1;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
                {
                    Width = w;
                });

                Web.InvalidateVisual();
            }
            catch { }
        });
    }

    public void ForceClose()
    {
        // Idempotente: varios paneles/eventos pueden pedir el cierre del mismo panel.
        if (IsClosed) return;
        _forceClose = true;
        try { Close(); } catch (InvalidOperationException) { /* ya se está cerrando */ }
    }

    private void BtnReload_Click(object sender, RoutedEventArgs e) => Web.CoreWebView2?.Reload();
    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => HidePanel("minimize");
    private void BtnClose_Click(object sender, RoutedEventArgs e) => ForceClose();

    /// <summary>
    /// Extrae el conteo de no leídos del título de la web app. La mayoría usa
    /// formatos como "(3) WhatsApp", "WhatsApp (3)" o "• Inbox (12)".
    /// </summary>
    private void UpdateUnread(string? title)
    {
        int count = 0;
        if (!string.IsNullOrEmpty(title))
        {
            var m = System.Text.RegularExpressions.Regex.Match(title, @"\((\d+)\)");
            if (m.Success && int.TryParse(m.Groups[1].Value, out var n)) count = n;
        }
        if (count == Unread) return;
        Unread = count;
        UnreadChanged?.Invoke(this);
    }

    private static readonly string[] AuthHosts =
    {
        "accounts.google.com", "login.microsoftonline.com", "login.live.com",
        "appleid.apple.com", "facebook.com", "auth0.com", "okta.com", "duosecurity.com"
    };

    /// <summary>True si la URL es de un proveedor de login federado (Google, Microsoft…).</summary>
    private static bool IsAuthUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var host = uri.Host;
        return AuthHosts.Any(a => host.Equals(a, StringComparison.OrdinalIgnoreCase)
                               || host.EndsWith("." + a, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Ventanas nuevas (target=_blank, window.open). Por defecto van al navegador, salvo
    /// los logins: si salieran, la sesión quedaría en el navegador y no en el panel.
    /// - Popup con tamaño (OAuth) de la app o de un login → ventana propia con el mismo
    ///   perfil, para conservar window.opener.
    /// - Link a un login (ej. "Acceder", "Agregar otra cuenta" de Gmail) → en el panel.
    /// </summary>
    private async void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs ev)
    {
        var url = ev.Uri ?? "";
        bool auth = IsAuthUrl(url);
        bool blank = url.Length == 0 || url.StartsWith("about:blank", StringComparison.OrdinalIgnoreCase);
        bool sizedPopup = ev.WindowFeatures.HasSize;

        if (sizedPopup && _webEnv != null && (auth || blank || IsSameApp(url)))
        {
            var deferral = ev.GetDeferral();
            AuthPopupWindow? popup = null;
            try
            {
                popup = new AuthPopupWindow(this, ev.WindowFeatures);
                popup.Show();
                ev.NewWindow = await popup.InitAsync(_webEnv, WebViewEnvironment.ProfileNameFor(_app.Id));
            }
            catch (Exception ex)
            {
                DebugLog.Write($"[{_app.Name}] auth popup failed: {ex.Message}");
                try { popup?.Close(); } catch { }
                ev.Handled = true;
                if (!blank) OpenInBrowser(url);
            }
            finally { deferral.Complete(); }
            return;
        }

        ev.Handled = true;
        if (auth) Web.CoreWebView2.Navigate(url);
        else if (!blank) OpenInBrowser(url);
    }

    /// <summary>True si la URL pertenece al mismo dominio raíz que la app (queda en el panel).</summary>
    private bool IsSameApp(string url)
    {
        try
        {
            var host = new Uri(url).Host;
            // Flujos de login federado (Google, Microsoft, etc.) deben quedar en el panel.
            if (IsAuthUrl(url)) return true;

            var target = RootDomain(host);
            var appHost = RootDomain(new Uri(_app.Url).Host);
            return string.Equals(target, appHost, StringComparison.OrdinalIgnoreCase);
        }
        catch { return true; } // ante la duda, no sacar del panel
    }

    /// <summary>Solo navegaciones http/https se consideran para externalizar.</summary>
    private static bool IsTopLevel(Microsoft.Web.WebView2.Core.CoreWebView2NavigationStartingEventArgs ev)
    {
        if (string.IsNullOrEmpty(ev.Uri)) return false;
        return ev.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || ev.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Dominio raíz (últimas dos etiquetas) para comparar ignorando subdominios.</summary>
    private static string RootDomain(string host)
    {
        var parts = host.Split('.');
        return parts.Length <= 2 ? host : string.Join('.', parts[^2], parts[^1]);
    }

    /// <summary>
    /// Abre la URL en el navegador atachado (Edge). Usa msedge.exe para forzar Edge;
    /// si falla, cae al navegador por defecto del sistema.
    /// </summary>
    private void OpenInBrowser(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "msedge.exe",
                Arguments = $"\"{url}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch { /* sin navegador disponible */ }
        }
    }

    private void RecordHistory(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return; // excluye about:blank, etc.

        var current = HistoryStore.Get(_app.Id);
        if (current.Count > 0 && string.Equals(current[0], url, StringComparison.OrdinalIgnoreCase)) return;

        HistoryStore.Record(_app.Id, url);
    }

    private void BtnHistory_Click(object sender, RoutedEventArgs e)
    {
        var menu = new System.Windows.Controls.ContextMenu();
        var history = HistoryStore.Get(_app.Id);
        if (history.Count == 0)
        {
            menu.Items.Add(new System.Windows.Controls.MenuItem
            { Header = Loc.T("AppHost_NoHistory"), IsEnabled = false });
        }
        else
        {
            foreach (var url in history)
            {
                var item = new System.Windows.Controls.MenuItem { Header = Shorten(url) };
                var target = url;
                item.Click += (_, _) => Web.CoreWebView2?.Navigate(target);
                menu.Items.Add(item);
            }
        }
        menu.PlacementTarget = BtnHistory;
        menu.IsOpen = true;
    }

    private static string Shorten(string url)
    {
        try
        {
            var u = new Uri(url);
            var s = u.Host + u.PathAndQuery;
            return s.Length > 60 ? s[..57] + "…" : s;
        }
        catch { return url.Length > 60 ? url[..57] + "…" : url; }
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        // Esperamos un frame: si el foco fue a otra ventana de QuickPanel
        // (el botón flotante, el menú, otro panel), no ocultamos.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            if (_forceClose || _hidden || _pinned) return;
            var active = System.Windows.Application.Current.Windows
                .OfType<Window>()
                .FirstOrDefault(w => w.IsActive);

            bool focusOnOwnWindow = active != null && active != this;
            if (focusOnOwnWindow) return;

            // Si el foco se fue a un diálogo del sistema lanzado por la app o por
            // WebView2 (ej. el selector de archivos al adjuntar en WhatsApp/Gmail),
            // NO ocultar: ocultar el panel cancela ese diálogo.
            if (ForegroundIsAppOrWebViewDialog()) return;

            // Red de seguridad universal: si la ventana nueva en foreground se
            // solapa físicamente con este panel, es parte de la misma interacción
            // visual (flyouts nativos del navegador como "Descargas", prompts de
            // permisos, sugerencias de autocompletado, menús contextuales) sin
            // importar de qué proceso venga. A diferencia del chequeo anterior
            // (que depende de reconocer el proceso/clase exactos), esto cubre
            // cualquier popup que aparezca visualmente sobre o pegado al panel.
            if (ForegroundOverlapsThisPanel()) return;

            // Modo navegador: solo ocultamos si el foco fue específicamente a la ventana
            // del navegador a la que este panel está anclado (click en la página, una
            // pestaña, la barra de direcciones, etc.). Si se fue a cualquier otra
            // ventana/app —incluido minimizar el navegador o cambiar a otra
            // ventana de Edge distinta— el panel se queda abierto.
            // Modo escritorio (_edgeHwnd Zero): el "fondo" es todo lo demás, así que un
            // click en cualquier otra ventana o en el escritorio lo oculta, como un flyout.
            // Para dejarlo abierto mientras se usa otra app está el pin.
            if (_edgeHwnd != IntPtr.Zero && Win32.GetForegroundWindow() != _edgeHwnd) return;

            HidePanel("deactivated");
        });
    }

    /// <summary>
    /// True si la ventana en foreground es chica (del tamaño de un flyout/popup,
    /// no de una ventana de aplicación real) Y se solapa con este panel —con un
    /// margen de tolerancia, porque varios flyouts nativos se dibujan pegados al
    /// borde sin solapar ni un píxel.
    ///
    /// El requisito de tamaño es deliberado: sin él, cualquier ventana grande que
    /// simplemente ocupe la misma zona de pantalla (otra app maximizada, por
    /// ejemplo) calificaría como "solapada" y el panel nunca se ocultaría aunque
    /// el click sí haya sido realmente afuera — rompiendo el propósito del
    /// auto-hide. Los popups reales (downloads, autocompletado, permisos, menús
    /// contextuales) son chicos casi sin excepción.
    /// </summary>
    private bool ForegroundOverlapsThisPanel()
    {
        try
        {
            var fg = Win32.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;

            if (PresentationSource.FromVisual(this) is not HwndSource src) return false;
            var selfHwnd = src.Handle;
            if (fg == selfHwnd) return true;

            if (!Win32.GetWindowRect(fg, out var fgRect)) return false;

            const int maxFlyoutWidth = 600;
            const int maxFlyoutHeight = 700;
            if (fgRect.Width > maxFlyoutWidth || fgRect.Height > maxFlyoutHeight) return false;

            if (!Win32.GetWindowRect(selfHwnd, out var selfRect)) return false;

            const int margin = 32; // px de tolerancia para flyouts pegados al borde
            bool intersects =
                fgRect.Left < selfRect.Right + margin &&
                fgRect.Right > selfRect.Left - margin &&
                fgRect.Top < selfRect.Bottom + margin &&
                fgRect.Bottom > selfRect.Top - margin;

            return intersects;
        }
        catch { return false; }
    }

    /// <summary>
    /// True si la ventana en foreground es un diálogo del sistema (abrir/guardar
    /// archivo), pertenece al proceso de QuickPanel, o pertenece al proceso de
    /// WebView2 (msedgewebview2.exe). Este último caso cubre los popups y diálogos
    /// NATIVOS que el motor abre en su propio proceso —date pickers, dropdowns de
    /// &lt;select&gt;, window.open, algunos overlays/modales— que son top-level
    /// independientes y, al robar el foco, hacían que el panel se ocultara como si
    /// el click hubiera sido afuera.
    /// </summary>
    private static bool ForegroundIsAppOrWebViewDialog()
    {
        try
        {
            var fg = Win32.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;

            var cls = Win32.GetClassNameOf(fg);
            // Diálogos comunes (abrir archivo, guardar, imprimir) usan la clase
            // estándar de diálogo Win32 "#32770". Ese es el caso a proteger.
            if (cls == "#32770") return true;

            Win32.GetWindowThreadProcessId(fg, out uint pid);
            if (pid == 0) return false;

            // Diálogos del propio proceso de QuickPanel.
            if ((int)pid == Environment.ProcessId) return true;

            // Ventanas del proceso del motor WebView2: son del contenido del propio
            // panel (un click sobre un modal de la página NO es un click afuera).
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                if (string.Equals(p.ProcessName, "msedgewebview2", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch { /* el proceso pudo haber terminado entre el foreground y esta consulta */ }

            return false;
        }
        catch { return false; }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_forceClose)
        {
            e.Cancel = true;
            HidePanel("closing");
            return;
        }
        try { _suspendTimer?.Stop(); } catch { }
        // El evento es estático y hay un panel por app abierta: sin esto, cada panel
        // cerrado quedaría vivo por siempre colgado del caché de íconos.
        try { IconCache.IconUpdated -= OnIconUpdated; } catch { }
        try { System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged; } catch { }
        try { Web.Dispose(); } catch { } // con el browser muerto puede lanzar
        base.OnClosing(e);
    }
}
