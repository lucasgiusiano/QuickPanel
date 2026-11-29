using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using QuickPanel.Core;
using QuickPanel.Models;
using QuickPanel.Services;
using QuickPanel.Services.CloudSync;

namespace QuickPanel.Settings;

public partial class SettingsWindow : Window
{
    private readonly OverlayManager? _manager;
    private bool _loadingLang;
    private bool _suppressAutoClose;
    private bool _loadingSync;
    private bool _loadingProxy;
    private bool _restartClicked; // ya se pidió reiniciar: no reactivar el botón

    private static readonly string[] SeedPalette =
    {
        "#6366F1", "#8B5CF6", "#EC4899", "#EF4444", "#F59E0B",
        "#10B981", "#06B6D4", "#3B82F6", "#64748B", "#14B8A6"
    };

    public SettingsWindow(OverlayManager? manager)
    {
        _manager = manager;
        InitializeComponent();
        BuildSwatches();
        BuildPanelSizeRow();
        BuildMenuSizeRow();
        BuildDockSizeRow();
        LoadState();
        RefreshSyncState();

        VersionText.Text = $"QuickPanel v{StartupService.AppVersionString}";

        Deactivated += OnDeactivated;
    }

    /// <summary>
    /// Cierra la ventana al hacer clic afuera, salvo que el foco se haya ido a un
    /// modal hijo (Administrar apps, capturador de hotkey, selector de archivo, etc.).
    /// </summary>
    private void OnDeactivated(object? sender, EventArgs e)
    {
        // Durante un flujo de sync (OAuth abre el navegador y roba foco), no autocerrar.
        if (_suppressAutoClose) return;

        // Si otra ventana de la propia app quedó activa, es un modal hijo: no cerrar.
        foreach (Window w in Application.Current.Windows)
            if (w != this && w.IsActive)
                return;

        // Diferir: si en el próximo ciclo seguimos sin foco y sin modal, cerrar.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsActive) return; // recuperó el foco
            foreach (Window w in Application.Current.Windows)
                if (w != this && w.IsActive)
                    return;       // un modal hijo tomó el foco
            Close();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void BuildSwatches()
    {
        foreach (var hex in SeedPalette)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);

            var dot = new Ellipse
            {
                Width           = 34,
                Height          = 34,
                Margin          = new Thickness(0),
                Fill            = new SolidColorBrush(c),
                Cursor          = Cursors.Hand,
                Stroke          = Brushes.Transparent,
                StrokeThickness = 3
            };

            if (string.Equals(hex, SettingsService.Current.SeedColor, StringComparison.OrdinalIgnoreCase))
                dot.Stroke = (Brush)FindResource("Md3OnSurface");

            dot.MouseLeftButtonUp += (_, _) =>
            {
                SettingsService.Current.SeedColor = hex;
                SettingsService.Save();
                ThemeService.Apply(hex, SettingsService.Current.ThemeMode);
                foreach (var child in Swatches.Children.OfType<Grid>().Select(g => g.Children.OfType<Ellipse>().First()))
                    child.Stroke = Brushes.Transparent;
                dot.Stroke = (Brush)FindResource("Md3OnSurface");
            };

            var cell = new Grid { Margin = new Thickness(4) };
            cell.Children.Add(dot);
            Swatches.Children.Add(cell);
        }
    }

    // ── Selector de tamaño del panel de apps (ícono: ventana) ──

    private RadioButton? _sizeS, _sizeM, _sizeL;

    private void BuildPanelSizeRow()
    {
        PanelSizeRow.Children.Clear();
        _sizeS = SizeOption(PanelSizeRow, "S", "520,900",  WindowGlyph(0.55), Size_Click);
        _sizeM = SizeOption(PanelSizeRow, "M", "1040,1400", WindowGlyph(0.78), Size_Click);
        _sizeL = SizeOption(PanelSizeRow, "L", "1560,2000", WindowGlyph(1.00), Size_Click);
    }

    // ── Selector de tamaño del menú flotante (ícono: columna de círculos) ──

    private RadioButton? _menuS, _menuM, _menuL;

    private void BuildMenuSizeRow()
    {
        MenuSizeRow.Children.Clear();
        _menuS = SizeOption(MenuSizeRow, "S", "40", DotsGlyph(0.7),  MenuSize_Click);
        _menuM = SizeOption(MenuSizeRow, "M", "48", DotsGlyph(0.85), MenuSize_Click);
        _menuL = SizeOption(MenuSizeRow, "L", "58", DotsGlyph(1.0),  MenuSize_Click);
    }

    // ── Selector de tamaño del dock (ícono: barra con íconos) ──
    // Normal es el tamaño de siempre y el máximo; Medium y Slim lo achican.

    private RadioButton? _dockNormal, _dockMedium, _dockSlim;

    private void BuildDockSizeRow()
    {
        DockSizeRow.Children.Clear();
        _dockNormal = SizeOption(DockSizeRow, "Normal", "1",    BarGlyph(1.0),  DockSize_Click);
        _dockMedium = SizeOption(DockSizeRow, "Medium", "0.84", BarGlyph(0.84), DockSize_Click);
        _dockSlim   = SizeOption(DockSizeRow, "Slim",   "0.69", BarGlyph(0.69), DockSize_Click);
    }

    /// <summary>Ícono de "barra del dock": píldora vertical con puntos (las apps). El
    /// grosor cambia con el tamaño, así se ve de un vistazo cuál es el más delgado.</summary>
    private FrameworkElement BarGlyph(double scale)
    {
        double w = Math.Round(14 * scale), dot = Math.Round(7 * scale);
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        for (int i = 0; i < 3; i++)
            sp.Children.Add(new Ellipse
            {
                Width = dot, Height = dot, Margin = new Thickness(0, 1.5, 0, 1.5),
                Fill = (Brush)FindResource("Md3OnSurfaceVariant")
            });
        return new Border
        {
            Width = w, Height = 28, CornerRadius = new CornerRadius(w / 2),
            Background = (Brush)FindResource("Md3SurfaceContainerHigh"),
            BorderBrush = (Brush)FindResource("Md3OnSurfaceVariant"),
            BorderThickness = new Thickness(1.2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = sp
        };
    }

    private void DockSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;
        SettingsService.Current.DockScale = double.Parse(tag, System.Globalization.CultureInfo.InvariantCulture);
        SettingsService.Save();
        App.RefreshDockLayouts(); // en caliente, en todas las ventanas/monitores
    }

    /// <summary>
    /// Tarjeta de opción de tamaño: ícono representativo arriba, letra S/M/L abajo,
    /// con badge de plan superpuesto si corresponde.
    /// </summary>
    private RadioButton SizeOption(Panel host, string label, string tag, FrameworkElement glyph,
        RoutedEventHandler onClick)
    {
        var rb = new RadioButton
        {
            GroupName = host.Name,   // un grupo por fila (panel, menú, dock)
            Tag       = tag,
            Margin    = new Thickness(0, 0, 10, 0),
            Style     = (Style)FindResource("SizeCardRadio")
        };

        var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var glyphHost = new Grid { Width = 40, Height = 32, HorizontalAlignment = HorizontalAlignment.Center };
        glyphHost.Children.Add(glyph);
        content.Children.Add(glyphHost);
        content.Children.Add(new TextBlock
        {
            Text                = label,
            FontSize            = 11,
            FontWeight          = FontWeights.Medium,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin              = new Thickness(0, 4, 0, 0),
            Foreground          = (Brush)FindResource("Md3OnSurfaceVariant")
        });

        rb.Content = content;

        rb.Click += onClick;
        host.Children.Add(rb);
        return rb;
    }

    /// <summary>Ícono de "ventana": representa el panel donde se abren las apps.</summary>
    private FrameworkElement WindowGlyph(double scale)
    {
        // Ventana estilizada: marco con barra de título integrada arriba.
        double w = Math.Round(20 * scale), h = Math.Round(24 * scale);

        var bar = new Border
        {
            Height       = Math.Max(3, Math.Round(h * 0.22)),
            Background    = (Brush)FindResource("Md3OnSurfaceVariant"),
            VerticalAlignment = VerticalAlignment.Top
        };

        var inner = new Grid();
        inner.Children.Add(bar);

        var border = new Border
        {
            Width           = w,
            Height          = h,
            CornerRadius    = new CornerRadius(4),
            Background      = (Brush)FindResource("Md3SurfaceContainerHigh"),
            BorderBrush     = (Brush)FindResource("Md3OnSurfaceVariant"),
            BorderThickness = new Thickness(1.4),
            ClipToBounds    = true,
            VerticalAlignment   = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child           = inner
        };
        return border;
    }

    /// <summary>Ícono de "columna de círculos": representa los ítems del menú flotante.</summary>
    private FrameworkElement DotsGlyph(double scale)
    {
        var sp = new StackPanel
        {
            VerticalAlignment   = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        for (int i = 0; i < 3; i++)
        {
            double d = (8 + i * 2) * scale; // crecen levemente hacia abajo, como en el menú real
            sp.Children.Add(new Ellipse
            {
                Width      = d,
                Height     = d,
                Margin     = new Thickness(0, 1.5, 0, 1.5),
                Fill       = (Brush)FindResource(i == 1 ? "Md3Primary" : "Md3OnSurfaceVariant")
            });
        }
        return sp;
    }

    private void LoadState()
    {
        var s = SettingsService.Current;
        (s.PanelWidth switch
        {
            <= 520  => _sizeS,
            >= 1560 => _sizeL,
            _       => _sizeM
        })!.IsChecked = true;

        (s.MenuItemSize switch
        {
            <= 40 => _menuS,
            >= 58 => _menuL,
            _     => _menuM
        })!.IsChecked = true;

        (s.DockScale switch
        {
            <= 0.75 => _dockSlim,
            < 0.95  => _dockMedium,
            _       => _dockNormal
        })!.IsChecked = true;

        ChkStartup.IsChecked = s.RunAtStartup;
        ChkAutoHide.IsChecked = s.AutoHide;
        ChkBadges.IsChecked = s.ShowBadges;
        ChkLite.IsChecked = s.LiteMode;
        ChkLowMem.IsChecked = s.LowMemoryWhenHidden;
        ChkSendDownloads.IsChecked = s.SendDownloadsToBrowser;
        ChkPreload.IsChecked = s.PreloadPanels;
        UpdatePreloadEnabled();
        (s.PanelAnimation switch
        {
            PanelAnimation.Fancy => AnimFancy,
            PanelAnimation.Off   => AnimOff,
            _                    => AnimQuick
        }).IsChecked = true;
        ChkDockClick.IsChecked = s.DockClickToOpen;
        ChkHideHandle.IsChecked = s.HideDockHandle;
        ChkFullscreen.IsChecked = s.HideInFullscreen;
        (s.MenuMode == MenuMode.Dock ? ModeDock : ModeMaterial).IsChecked = true;
        (s.AnchorMode == AnchorMode.Desktop ? AnchorDesktop : AnchorBrowser).IsChecked = true;
        (s.DesktopMonitors switch
        {
            DesktopMonitors.Secondary => MonSecondary,
            DesktopMonitors.All       => MonAll,
            _                         => MonPrimary
        }).IsChecked = true;
        LoadProxyState();
        UpdateAnchorOptions();
        UpdateDockOptions();
        PopulateStartAppCombo();
        PopulateLanguageCombo();
        UpdateFloatingMenuAvailability();
        BuildActionHotkeys();

        (s.ThemeMode switch
        {
            ThemeMode.Light  => ThemeLight,
            ThemeMode.System => ThemeSystem,
            _                => ThemeDark
        }).IsChecked = true;

        NavGeneral.IsChecked = true;
        ShowSection(SecGeneral);
    }

    // ── Navegación por secciones ──

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb) return;
        var target = rb.Name switch
        {
            nameof(NavGeneral)       => SecGeneral,
            nameof(NavApps)          => SecApps,
            nameof(NavFloatingMenu)  => SecFloatingMenu,
            nameof(NavDock)          => SecDock,
            nameof(NavTheme)         => SecTheme,
            nameof(NavNotifications) => SecNotifications,
            nameof(NavPerformance)   => SecPerformance,
            nameof(NavHotkeys)       => SecHotkeys,
            nameof(NavBackup)        => SecBackup,
            _                        => SecGeneral
        };
        ShowSection(target);
    }

    private void ShowSection(StackPanel target)
    {
        foreach (var sec in new[] { SecGeneral, SecApps, SecFloatingMenu, SecDock, SecTheme,
                                     SecNotifications, SecPerformance, SecHotkeys, SecBackup })
            sec.Visibility = sec == target ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// La sección "Menú flotante" (mover botón, tamaño del menú de puntos) solo tiene
    /// sentido en modo Material: en modo Dock no hay botón que mover ni menú de puntos
    /// que dimensionar. La ocultamos del panel lateral y, si era la sección activa,
    /// volvemos a General para no dejar la ventana en un estado vacío.
    /// </summary>
    private void UpdateFloatingMenuAvailability()
    {
        bool isDock = SettingsService.Current.MenuMode == MenuMode.Dock;
        // Cada modo tiene su propia sección con todas sus opciones: "Menú flotante" en
        // Material, "Dock" en Dock. Solo se muestra la del modo activo.
        NavFloatingMenu.Visibility = isDock ? Visibility.Collapsed : Visibility.Visible;
        NavDock.Visibility         = isDock ? Visibility.Visible : Visibility.Collapsed;

        if ((isDock && SecFloatingMenu.Visibility == Visibility.Visible) ||
            (!isDock && SecDock.Visibility == Visibility.Visible))
        {
            NavGeneral.IsChecked = true;
            ShowSection(SecGeneral);
        }
    }

    /// <summary>Llena el combo de idioma: "Sistema" (automático) + nombres nativos.
    /// Los nombres nativos no se traducen (se ven igual en cualquier idioma).</summary>
    private void PopulateLanguageCombo()
    {
        _loadingLang = true;
        LanguageCombo.Items.Clear();

        void Add(string label, Lang? tag) =>
            LanguageCombo.Items.Add(new ComboBoxItem { Content = label, Tag = tag });

        Add(Loc.T("Common_System"), null);          // automático
        Add("English",  Lang.English);
        Add("Español",  Lang.Spanish);
        Add("Deutsch",  Lang.German);
        Add("Français", Lang.French);
        Add("Italiano", Lang.Italian);
        Add("Português", Lang.Portuguese);
        Add("日本語",    Lang.Japanese);
        Add("简体中文",  Lang.ChineseSimplified);
        Add("繁體中文",  Lang.ChineseTraditional);

        var cur = SettingsService.Current.Language;
        for (int i = 0; i < LanguageCombo.Items.Count; i++)
        {
            var tag = ((ComboBoxItem)LanguageCombo.Items[i]).Tag;
            Lang? val = tag is Lang lv ? lv : (Lang?)null;
            if (val == cur) { LanguageCombo.SelectedIndex = i; break; }
        }
        if (LanguageCombo.SelectedIndex < 0) LanguageCombo.SelectedIndex = 0;

        _loadingLang = false;
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingLang) return;
        if (LanguageCombo.SelectedItem is not ComboBoxItem item) return;

        Lang? sel = item.Tag is Lang l ? l : (Lang?)null;
        if (SettingsService.Current.Language == sel) return;

        SettingsService.Current.Language = sel;
        SettingsService.Save();
        Loc.Init(sel);            // aplica de inmediato al resto de la app
        App.RebuildOverlays();    // menús/tooltips de los overlays toman el nuevo idioma

        // La extensión {loc:Loc} resuelve al cargar el XAML, no en vivo: reabrimos esta
        // ventana para que su propia interfaz se muestre ya en el idioma elegido.
        var mgr = _manager;
        if (mgr != null)
            Dispatcher.BeginInvoke(new Action(() => mgr.OpenSettings()),
                System.Windows.Threading.DispatcherPriority.Background);
        Close();
    }

    private void Move_Click(object sender, RoutedEventArgs e)
    {
        // Sirve para el botón flotante y para la pestaña del dock. Si los overlays se
        // recrearon (cambio de anclaje/borde), el que abrió esta ventana ya no existe.
        var mgr = (_overlaysRebuilt ? null : _manager) ?? App.ActiveOverlay;
        if (mgr == null)
        {
            MessageBox.Show(Loc.T("Settings_MoveFromButton"),
                "QuickPanel", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        mgr.EnterMoveMode();
        Close();
    }

    private void Size_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string tag)
        {
            var parts = tag.Split(',');
            SettingsService.Current.PanelWidth  = double.Parse(parts[0]);
            SettingsService.Current.PanelHeight = double.Parse(parts[1]);
            SettingsService.Save();

            // Aplicar en caliente a los paneles ya abiertos (antes había que
            // cerrarlos y reabrirlos para que tomara el nuevo tamaño).
            App.ReanchorAllPanels();
        }
    }

    private void MenuSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;

        SettingsService.Current.MenuItemSize = double.Parse(tag);
        SettingsService.Save();
    }

    private async void Startup_Click(object sender, RoutedEventArgs e)
    {
        bool on = ChkStartup.IsChecked == true;
        SettingsService.Current.RunAtStartup = on;
        SettingsService.Save();
        await StartupService.SetRunAtStartupAsync(on);
    }

    private void MenuMode_Click(object sender, RoutedEventArgs e)
    {
        var mode = ModeDock.IsChecked == true ? MenuMode.Dock : MenuMode.Material;
        if (SettingsService.Current.MenuMode == mode) return;

        SettingsService.Current.MenuMode = mode;
        SettingsService.Save();
        // Cambia el tipo de ventana de control: hay que recrear los overlays.
        App.RebuildOverlays();
        _overlaysRebuilt = true;
        // El botón flotante y su menú de puntos no existen en modo Dock: ocultar esa
        // sección y quitar el atajo "Mover botón" (no aplica) de la lista de Atajos.
        UpdateFloatingMenuAvailability();
        UpdateDockOptions();
        BuildActionHotkeys();
    }

    /// <summary>
    /// Opciones del Dock: visibles solo en modo Dock. "Abrir solo con clic" y "Ocultar
    /// pestaña" son excluyentes (sin pestaña no habría forma de abrir el dock): mientras una
    /// está activa, la otra queda deshabilitada. El dock aplica los cambios en caliente.
    /// </summary>
    private void UpdateDockOptions()
    {
        var s = SettingsService.Current;
        ChkHideHandle.IsEnabled = !s.DockClickToOpen;
        ChkDockClick.IsEnabled  = !s.HideDockHandle;
    }

    // ── Anclaje (navegador / escritorio), monitores y borde del dock ──

    /// <summary>Tras recrear los overlays, el que abrió esta ventana ya no existe: las
    /// acciones que lo necesitan (mover) usan el overlay activo actual.</summary>
    private bool _overlaysRebuilt;

    private void RebuildOverlaysFromSettings()
    {
        SettingsService.Save();
        App.RebuildOverlays();
        _overlaysRebuilt = true;
    }

    /// <summary>
    /// Opciones que dependen del anclaje: monitores (solo escritorio) y el borde del dock
    /// ("Arriba" solo en escritorio; en el navegador taparía pestañas y barra de direcciones).
    /// "Secundario"/"Todos" requieren más de un monitor.
    /// </summary>
    private void UpdateAnchorOptions()
    {
        var s = SettingsService.Current;
        bool desktop = s.AnchorMode == AnchorMode.Desktop;
        DesktopOptions.Visibility = desktop ? Visibility.Visible : Visibility.Collapsed;

        // Enviar descargas al navegador solo aplica en modo navegador.
        ChkSendDownloads.IsEnabled = !desktop;
        TxtSendDownloadsDesc.Opacity = desktop ? 0.38 : 1.0;

        bool multi = MonitorAnchor.MonitorCount > 1;
        MonSecondary.IsEnabled = multi;
        MonAll.IsEnabled = multi;

        EdgeTop.Visibility = desktop ? Visibility.Visible : Visibility.Collapsed;
        var edge = desktop ? s.DesktopDockEdge : (s.DockEdge == DockEdge.Top ? DockEdge.Right : s.DockEdge);
        (edge switch
        {
            DockEdge.Left   => EdgeLeft,
            DockEdge.Bottom => EdgeBottom,
            DockEdge.Top    => EdgeTop,
            _               => EdgeRight
        }).IsChecked = true;
    }

    // ── Proxy ────────────────────────────────────────────────────────

    /// <summary>Puebla los controles del proxy desde los ajustes (sin disparar guardados).</summary>
    private void LoadProxyState()
    {
        var s = SettingsService.Current;
        _loadingProxy = true;
        (s.ProxyMode == ProxyMode.Manual ? ProxyManual : ProxySystem).IsChecked = true;
        TxtProxyServer.Text = s.ProxyServer;
        TxtProxyBypass.Text = s.ProxyBypass;
        _loadingProxy = false;
        ProxyManualOptions.Visibility = s.ProxyMode == ProxyMode.Manual ? Visibility.Visible : Visibility.Collapsed;
        ValidateProxyFields(save: false);
        UpdateProxyRestartNote();
    }

    private void Proxy_Click(object sender, RoutedEventArgs e)
    {
        var mode = ProxyManual.IsChecked == true ? ProxyMode.Manual : ProxyMode.System;
        var s = SettingsService.Current;
        if (s.ProxyMode != mode)
        {
            s.ProxyMode = mode;
            SettingsService.Save();
        }
        ProxyManualOptions.Visibility = mode == ProxyMode.Manual ? Visibility.Visible : Visibility.Collapsed;
        ValidateProxyFields(save: false);
        UpdateProxyRestartNote();
    }

    private void ProxyText_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loadingProxy) return;
        ValidateProxyFields(save: true);
        UpdateProxyRestartNote();
    }

    /// <summary>
    /// Valida servidor y excepciones. Si algo es inválido muestra el error y no guarda;
    /// si ambos son válidos oculta el error y (si <paramref name="save"/>) guarda lo escrito.
    /// Servidor vacío es válido (Manual sin servidor = sin proxy).
    /// </summary>
    private void ValidateProxyFields(bool save)
    {
        // En modo Sistema los campos manuales no se usan: no se validan ni bloquean el reinicio.
        if (ProxyManual.IsChecked != true)
        {
            TxtProxyError.Visibility = Visibility.Collapsed;
            BtnProxyRestart.IsEnabled = !_restartClicked;
            return;
        }

        var server = TxtProxyServer.Text.Trim();
        var bypass = TxtProxyBypass.Text.Trim();

        string? errorKey = null;
        if (server.Length > 0 && !WebViewEnvironment.TryNormalizeProxyServer(server, out _))
            errorKey = "Proxy_InvalidServer";
        else if (!WebViewEnvironment.TryNormalizeProxyBypass(bypass, out _))
            errorKey = "Proxy_InvalidBypass";

        if (errorKey != null)
        {
            TxtProxyError.Text = Loc.T(errorKey);
            TxtProxyError.Visibility = Visibility.Visible;
            BtnProxyRestart.IsEnabled = false; // no reiniciar con valores inválidos
            return;
        }

        TxtProxyError.Visibility = Visibility.Collapsed;
        BtnProxyRestart.IsEnabled = !_restartClicked;
        if (!save) return;
        var s = SettingsService.Current;
        if (s.ProxyServer == server && s.ProxyBypass == bypass) return;
        s.ProxyServer = server;
        s.ProxyBypass = bypass;
        SettingsService.SaveSoon(); // se llama en cada tecla: guardado diferido, no bloquea la UI
    }

    /// <summary>Muestra el aviso de reinicio solo si el environment ya se creó con otros argumentos.
    /// Si aún no se creó, el cambio se aplica al crearlo.</summary>
    private void UpdateProxyRestartNote()
    {
        var effective = WebViewEnvironment.EffectiveArguments;
        ProxyRestartPanel.Visibility =
            effective != null && WebViewEnvironment.BuildArguments() != effective
                ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ProxyRestart_Click(object sender, RoutedEventArgs e)
    {
        // Evita el doble clic mientras dura el reinicio.
        _restartClicked = true;
        BtnProxyRestart.IsEnabled = false;
        try
        {
            SettingsService.FlushPending(); // asegurar que el último texto quedó en disco
            await App.RestartAppAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[QuickPanel] Reinicio falló: {ex}");
        }
    }

    private void Anchor_Click(object sender, RoutedEventArgs e)
    {
        var mode = AnchorDesktop.IsChecked == true ? AnchorMode.Desktop : AnchorMode.Browser;
        if (SettingsService.Current.AnchorMode == mode) return;
        SettingsService.Current.AnchorMode = mode;
        UpdateAnchorOptions();
        RebuildOverlaysFromSettings(); // escritorio y navegador son excluyentes
    }

    private void Monitors_Click(object sender, RoutedEventArgs e)
    {
        var pref = MonAll.IsChecked == true       ? DesktopMonitors.All
                 : MonSecondary.IsChecked == true ? DesktopMonitors.Secondary
                 :                                  DesktopMonitors.Primary;
        if (SettingsService.Current.DesktopMonitors == pref) return;
        SettingsService.Current.DesktopMonitors = pref;
        RebuildOverlaysFromSettings();
    }

    private void Edge_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag
            || !Enum.TryParse<DockEdge>(tag, out var edge)) return;

        var s = SettingsService.Current;
        if (s.AnchorMode == AnchorMode.Desktop)
        {
            if (s.DesktopDockEdge == edge) return;
            s.DesktopDockEdge = edge;
        }
        else
        {
            if (edge == DockEdge.Top || s.DockEdge == edge) return; // Top no aplica al navegador
            s.DockEdge = edge;
        }
        RebuildOverlaysFromSettings(); // la barra cambia de forma: se recrean los docks
    }

    private void DockClick_Click(object sender, RoutedEventArgs e)
    {
        var s = SettingsService.Current;
        s.DockClickToOpen = ChkDockClick.IsChecked == true;
        if (s.DockClickToOpen && s.HideDockHandle)
        {
            s.HideDockHandle = false;          // defensivo: la UI ya lo impide
            ChkHideHandle.IsChecked = false;
        }
        SettingsService.Save();
        UpdateDockOptions();
    }

    private void HideHandle_Click(object sender, RoutedEventArgs e)
    {
        var s = SettingsService.Current;
        s.HideDockHandle = ChkHideHandle.IsChecked == true;
        if (s.HideDockHandle && s.DockClickToOpen)
        {
            s.DockClickToOpen = false;         // defensivo: la UI ya lo impide
            ChkDockClick.IsChecked = false;
        }
        SettingsService.Save();
        UpdateDockOptions();
    }

    /// <summary>Animación de apertura de paneles. Aplica desde la próxima apertura.</summary>
    private void Anim_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag
            || !Enum.TryParse<PanelAnimation>(tag, out var anim)) return;
        SettingsService.Current.PanelAnimation = anim;
        SettingsService.Save();
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.HideInFullscreen = ChkFullscreen.IsChecked == true;
        SettingsService.Save();
    }

    private void AutoHide_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.AutoHide = ChkAutoHide.IsChecked == true;
        SettingsService.Save();
    }

    private void Badges_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.ShowBadges = ChkBadges.IsChecked == true;
        SettingsService.Save();
    }

    private void LowMem_Click(object sender, RoutedEventArgs e)
    {
        // Aplica al ocultar el próximo panel; los ya ocultos no se tocan.
        SettingsService.Current.LowMemoryWhenHidden = ChkLowMem.IsChecked == true;
        SettingsService.Save();
    }

    private void SendDownloads_Click(object sender, RoutedEventArgs e)
    {
        // Aplica a las próximas descargas.
        SettingsService.Current.SendDownloadsToBrowser = ChkSendDownloads.IsChecked == true;
        SettingsService.Save();
    }

    private void Preload_Click(object sender, RoutedEventArgs e)
    {
        // Aplica a las próximas precargas; los paneles ya creados no se tocan.
        SettingsService.Current.PreloadPanels = ChkPreload.IsChecked == true;
        SettingsService.Save();
    }

    private void Lite_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.LiteMode = ChkLite.IsChecked == true;
        SettingsService.Save();
        // Algunos efectos (autofill, environment) aplican a paneles nuevos; otros
        // (suspensión, memoria, límite) aplican en caliente al ocultar/abrir.
        UpdatePreloadEnabled();
    }

    /// <summary>Con modo Lite la precarga no tiene efecto (OverlayManager.PreloadApp y
    /// App.OnStartup la excluyen): se deshabilita el control sin tocar el valor guardado.</summary>
    private void UpdatePreloadEnabled() => ChkPreload.IsEnabled = ChkLite.IsChecked != true;

    private static readonly (HotkeyAction action, string label)[] ActionList =
    {
        (HotkeyAction.ToggleMenu,      Loc.T("Hotkey_OpenCloseMenu")),
        (HotkeyAction.HideActivePanel, Loc.T("Hotkey_HideActivePanel")),
        (HotkeyAction.NextApp,         Loc.T("Hotkey_NextApp")),
        (HotkeyAction.PrevApp,         Loc.T("Hotkey_PrevApp")),
        (HotkeyAction.ToggleAutoHide,  Loc.T("Hotkey_ToggleAutoHide")),
        (HotkeyAction.MoveButton,      Loc.T("Hotkey_MoveButton")),
    };

    private void BuildActionHotkeys()
    {
        ActionHotkeysRow.Children.Clear();
        bool isDock = SettingsService.Current.MenuMode == MenuMode.Dock;

        foreach (var (action, label) in ActionList)
        {
            // "Mover botón" no aplica en modo Dock: no hay botón flotante que mover.
            if (isDock && action == HotkeyAction.MoveButton) continue;

            var key = action.ToString();
            SettingsService.Current.ActionHotkeys.TryGetValue(key, out var hk);

            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new TextBlock
            {
                Text = label, VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("Md3OnSurface")
            });

            var btn = new Button
            {
                Content = hk?.IsSet == true ? hk.ToString() : Loc.T("Common_Assign"),
                Style   = (Style)FindResource("Md3TextButton")
            };
            Grid.SetColumn(btn, 1);
            btn.Click += (_, _) => AssignActionHotkey(action, label);
            row.Children.Add(btn);

            ActionHotkeysRow.Children.Add(row);
        }
    }

    private void AssignActionHotkey(HotkeyAction action, string label)
    {
        var dlg = new HotkeyCaptureDialog(label) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Result == null) return;

        var hk = dlg.Result;
        if (hk.IsSet && ActionHotkeyTaken(hk, action))
        {
            MessageBox.Show(Loc.T("Common_DuplicateHotkey"),
                "QuickPanel", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SettingsService.Current.ActionHotkeys[action.ToString()] = hk;
        SettingsService.Save();
        App.ReloadHotkeys();
        BuildActionHotkeys();
    }

    private static bool ActionHotkeyTaken(Hotkey hk, HotkeyAction except)
    {
        string s = hk.ToString();
        if (SettingsService.Current.Apps.Any(a => a.Hotkey.IsSet && a.Hotkey.ToString() == s))
            return true;
        return SettingsService.Current.ActionHotkeys
            .Any(kv => kv.Key != except.ToString() && kv.Value != null && kv.Value.IsSet && kv.Value.ToString() == s);
    }

    private bool _populatingCombo;

    private void PopulateStartAppCombo()
    {
        _populatingCombo = true;
        StartAppCombo.Items.Clear();
        StartAppCombo.Items.Add(new System.Windows.Controls.ComboBoxItem { Content = Loc.T("Common_None"), Tag = "" });
        foreach (var app in SettingsService.Current.Apps)
            StartAppCombo.Items.Add(new System.Windows.Controls.ComboBoxItem { Content = app.Name, Tag = app.Id });

        var current = SettingsService.Current.StartAppId;
        StartAppCombo.SelectedIndex = 0;
        for (int i = 1; i < StartAppCombo.Items.Count; i++)
            if (((System.Windows.Controls.ComboBoxItem)StartAppCombo.Items[i]).Tag as string == current)
                StartAppCombo.SelectedIndex = i;
        _populatingCombo = false;
    }

    private void StartApp_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_populatingCombo) return;
        var tag = (StartAppCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string ?? "";
        SettingsService.Current.StartAppId = tag;
        SettingsService.Save();
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;
        var mode = Enum.Parse<ThemeMode>(tag);

        SettingsService.Current.ThemeMode = mode;
        SettingsService.Save();
        ThemeService.Apply(SettingsService.Current.SeedColor, mode);
    }

    private void Manage_Click(object sender, RoutedEventArgs e)
        => new ManageAppsWindow(_manager) { Owner = this }.ShowDialog();

    private void Header_Drag(object sender, MouseButtonEventArgs e)
    {
        try { DragMove(); } catch { }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter   = "QuickPanel config (*.json)|*.json",
            FileName = "quickpanel-config.json"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                SettingsService.Export(dlg.FileName);
                MessageBox.Show(Loc.T("Settings_ExportOk"), "QuickPanel",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch
            {
                MessageBox.Show(Loc.T("Settings_ExportFail"), "QuickPanel",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "QuickPanel config (*.json)|*.json"
        };
        if (dlg.ShowDialog() == true)
        {
            if (SettingsService.Import(dlg.FileName))
            {
                ThemeService.Apply(SettingsService.Current.SeedColor, SettingsService.Current.ThemeMode);
                App.ReanchorAllPanels();
                MessageBox.Show(Loc.T("Settings_ImportOk"), "QuickPanel",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
            }
            else
            {
                MessageBox.Show(Loc.T("Settings_ImportFail"), "QuickPanel",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    // ═══ Cloud Sync (Fase 2: merge + intervalos) ═══════════════════

    /// <summary>Refresca la UI según haya o no un proveedor vinculado.</summary>
    private void RefreshSyncState()
    {
        var provider = CloudSyncService.Current;
        bool linked = provider != null && !string.IsNullOrEmpty(SettingsService.Current.CloudAccount);

        SyncLinkedPanel.Visibility   = linked ? Visibility.Visible : Visibility.Collapsed;
        SyncUnlinkedPanel.Visibility = linked ? Visibility.Collapsed : Visibility.Visible;

        if (linked)
        {
            SyncStatusText.Text = string.Format(
                Loc.T("Sync_LinkedTo"), provider!.DisplayName, SettingsService.Current.CloudAccount);
            SyncLastText.Text = string.Format(Loc.T("Sync_LastPrefix"), FormatLastSync());
        }

        // Selector de intervalo (se carga sin disparar el handler).
        if (SyncIntervalCombo.Items.Count > 0)
        {
            _loadingSync = true;
            SyncIntervalCombo.SelectedIndex = (int)SettingsService.Current.SyncInterval;
            _loadingSync = false;
        }
    }

    /// <summary>Ejecuta una operación de sync suprimiendo el autocierre y deshabilitando la UI.</summary>
    private async Task RunSyncAsync(Func<Task> op)
    {
        _suppressAutoClose = true;
        SetSyncButtonsEnabled(false);
        SyncProgress.Visibility = Visibility.Visible;
        try { await op(); }
        catch (Exception ex)
        {
            LogSyncError(ex);
            MessageBox.Show(Loc.T("Sync_Error"), "QuickPanel", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SyncProgress.Visibility = Visibility.Collapsed;
            SetSyncButtonsEnabled(true);
            _suppressAutoClose = false;
            // Refresca la línea de "última sincronización" para las operaciones que dejan
            // la ventana abierta (subir, ya-al-día). Las que bajan config cierran la ventana.
            RefreshSyncState();
        }
    }

    /// <summary>Devuelve el momento de la última sync como texto relativo localizado
    /// ("recién", "hace 5 min", "hace 2 h", "hace 3 d") o "nunca" si no hay registro.</summary>
    private static string FormatLastSync()
    {
        var last = SettingsService.LastSyncSuccessUtc;
        if (last == null) return Loc.T("Sync_Never");

        var delta = DateTime.UtcNow - last.Value;
        if (delta < TimeSpan.Zero) delta = TimeSpan.Zero;

        if (delta.TotalMinutes < 1) return Loc.T("Sync_JustNow");
        if (delta.TotalHours   < 1) return string.Format(Loc.T("Sync_MinAgo"),   (int)delta.TotalMinutes);
        if (delta.TotalDays    < 1) return string.Format(Loc.T("Sync_HoursAgo"), (int)delta.TotalHours);
        return string.Format(Loc.T("Sync_DaysAgo"), (int)delta.TotalDays);
    }

    private void SetSyncButtonsEnabled(bool enabled)
    {
        BtnLinkGoogle.IsEnabled   = enabled;
        BtnLinkOneDrive.IsEnabled = enabled;
        BtnSyncNow.IsEnabled      = enabled;
        BtnSyncUpload.IsEnabled   = enabled;
        BtnSyncDownload.IsEnabled = enabled;
        BtnSyncUnlink.IsEnabled   = enabled;
    }

    private async void LinkGoogle_Click(object sender, RoutedEventArgs e) =>
        await LinkAsync(CloudProviderKind.GoogleDrive);

    private async void LinkOneDrive_Click(object sender, RoutedEventArgs e) =>
        await LinkAsync(CloudProviderKind.OneDrive);

    private async Task LinkAsync(CloudProviderKind kind)
    {
        await RunSyncAsync(async () =>
        {
            var account = await CloudSyncService.LinkAsync(kind);
            if (account == null) return; // canceló
            RefreshSyncState();

            // Primera reconciliación de esta PC.
            var first = await CloudSyncService.FirstSyncAsync();
            if (first.Outcome == SyncOutcome.NeedsReconcile)
                await ReconcileAsync();
            else
                ShowOutcome(first.Outcome);

            CloudSyncService.StartAutoSync();
        });
    }

    /// <summary>PC nueva con datos en ambos lados: preguntar usar nube / mantener local.</summary>
    private async Task ReconcileAsync()
    {
        var dlg = new SyncReconcileDialog { Owner = this };
        if (dlg.ShowDialog() != true) return; // cerró sin elegir: no tocar nada

        var r = dlg.UseCloud
            ? await CloudSyncService.ForceDownloadAsync()
            : await CloudSyncService.ForceUploadAsync();

        if (dlg.UseCloud && r.Outcome == SyncOutcome.Downloaded)
            ApplyDownloadedConfigAndClose();
        else
            ShowOutcome(r.Outcome);
    }

    private async void SyncNow_Click(object sender, RoutedEventArgs e)
    {
        await RunSyncAsync(async () =>
        {
            var r = await CloudSyncService.SyncAsync();
            if (r.Outcome is SyncOutcome.Merged or SyncOutcome.Downloaded)
            {
                ApplyDownloadedConfigAndClose();
                return;
            }
            ShowOutcome(r.Outcome);
        });
    }

    private async void SyncUpload_Click(object sender, RoutedEventArgs e) =>
        await RunSyncAsync(async () => ShowOutcome((await CloudSyncService.ForceUploadAsync()).Outcome));

    private async void SyncDownload_Click(object sender, RoutedEventArgs e)
    {
        await RunSyncAsync(async () =>
        {
            var r = await CloudSyncService.ForceDownloadAsync();
            if (r.Outcome == SyncOutcome.Downloaded) { ApplyDownloadedConfigAndClose(); return; }
            ShowOutcome(r.Outcome);
        });
    }

    private async void SyncUnlink_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(Loc.T("Sync_UnlinkConfirm"), "QuickPanel",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        await RunSyncAsync(async () =>
        {
            await CloudSyncService.UnlinkAsync();
            RefreshSyncState();
        });
    }

    private void SyncInterval_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSync) return;
        SettingsService.Current.SyncInterval = (SyncInterval)SyncIntervalCombo.SelectedIndex;
        SettingsService.Save();
        CloudSyncService.StartAutoSync();
    }

    /// <summary>Reaplica tema, reancla paneles y cierra (tras bajar/mergear config de otra PC).</summary>
    private void ApplyDownloadedConfigAndClose()
    {
        ThemeService.Apply(SettingsService.Current.SeedColor, SettingsService.Current.ThemeMode);
        App.ReanchorAllPanels();
        MessageBox.Show(Loc.T("Sync_DownloadOk"), "QuickPanel", MessageBoxButton.OK, MessageBoxImage.Information);
        Close();
    }

    private void ShowOutcome(SyncOutcome outcome)
    {
        string key = outcome switch
        {
            SyncOutcome.Uploaded  => "Sync_UploadOk",
            SyncOutcome.Merged    => "Sync_MergeOk",
            SyncOutcome.UpToDate  => "Sync_UpToDate",
            SyncOutcome.Conflicts => "Sync_Conflicts",
            SyncOutcome.Failed    => "Sync_Error",
            _ => ""
        };
        if (key.Length == 0) return;
        var icon = outcome == SyncOutcome.Failed ? MessageBoxImage.Error : MessageBoxImage.Information;
        MessageBox.Show(Loc.T(key), "QuickPanel", MessageBoxButton.OK, icon);
    }

    private static void LogSyncError(Exception ex)
    {
        try
        {
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "QuickPanel", "CloudSync");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(dir, "sync-error.log"),
                $"[{DateTime.Now:u}] {ex}\n\n");
        }
        catch { }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
