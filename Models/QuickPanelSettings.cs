using QuickPanel.Services;

namespace QuickPanel.Models;

/// <summary>Estilo del menú de apps.</summary>
public enum MenuMode
{
    /// <summary>Botón flotante redondo + menú radial (Material Design).</summary>
    Material,
    /// <summary>Barra lateral auto-ocultable anclada al borde derecho del navegador. Default.</summary>
    Dock
}

/// <summary>A qué se ancla QuickPanel.</summary>
public enum AnchorMode
{
    /// <summary>Un dock/botón por cada ventana del navegador (comportamiento clásico). Default.</summary>
    Browser,
    /// <summary>Anclado al escritorio (área de trabajo del monitor), sin depender del navegador.
    /// Excluyente con Browser: en este modo ningún navegador genera su propio dock.</summary>
    Desktop
}

/// <summary>En qué monitor(es) vive QuickPanel en modo escritorio.</summary>
public enum DesktopMonitors
{
    Primary,
    /// <summary>El primer monitor no principal. Si hay uno solo, cae al principal.</summary>
    Secondary,
    /// <summary>Uno independiente por monitor (como hoy con varias ventanas de navegador).</summary>
    All
}

/// <summary>Borde en el que se ancla el dock.</summary>
public enum DockEdge
{
    Right,
    Left,
    Bottom,
    /// <summary>Solo en modo escritorio: en modo navegador taparía pestañas y barra de direcciones.</summary>
    Top
}

/// <summary>Animación al abrir un panel: crece desde el ícono (o el botón flotante) que lo abrió.</summary>
public enum PanelAnimation
{
    /// <summary>Corta y sutil (~180ms). Default.</summary>
    Quick,
    /// <summary>Despliegue completo desde el ícono, con leve rebote (~420ms).</summary>
    Fancy,
    /// <summary>Sin animación: el panel aparece al instante (comportamiento clásico).</summary>
    Off
}

/// <summary>Origen del proxy que usan los paneles.</summary>
public enum ProxyMode
{
    /// <summary>Usa la configuración de proxy del sistema (comportamiento por defecto de WebView2).</summary>
    System = 0,
    /// <summary>Usa el servidor indicado en <c>ProxyServer</c>.</summary>
    Manual = 1
}

/// <summary>Posición relativa (0..1) del botón flotante dentro de su área de referencia.</summary>
public class RelPoint
{
    public double X { get; set; } = 0.97;
    public double Y { get; set; } = 0.92;
}

public class QuickPanelSettings
{
    /// <summary>Color semilla del esquema MD3 (hex).</summary>
    public string SeedColor { get; set; } = "#6366F1";

    /// <summary>Modo de tema: oscuro (default), claro o según el sistema.</summary>
    public ThemeMode ThemeMode { get; set; } = ThemeMode.Dark;

    /// <summary>Tamaño de las ventanas de app (DIPs).</summary>
    public double PanelWidth { get; set; } = 440;
    public double PanelHeight { get; set; } = 760;

    /// <summary>Diámetro de los círculos del menú flotante en DIPs.</summary>
    public double MenuItemSize { get; set; } = 48;

    /// <summary>Estilo del menú: botón flotante Material o barra Dock lateral (default).</summary>
    public MenuMode MenuMode { get; set; } = MenuMode.Dock;

    /// <summary>Idioma de la interfaz. null = automático (seguir el idioma de Windows).</summary>
    public Lang? Language { get; set; } = null;

    /// <summary>Posición del botón relativa al rect de la ventana de Edge (0..1).</summary>
    public double ButtonRelX { get; set; } = 0.97;
    public double ButtonRelY { get; set; } = 0.92;

    public bool RunAtStartup { get; set; } = true;

    // ── Modo escritorio y posición del dock ────────────────────────

    /// <summary>Anclaje: al navegador (default) o al escritorio.</summary>
    public AnchorMode AnchorMode { get; set; } = AnchorMode.Browser;

    /// <summary>Monitor(es) en modo escritorio. Default: el principal.</summary>
    public DesktopMonitors DesktopMonitors { get; set; } = DesktopMonitors.Primary;

    /// <summary>Borde del dock en modo navegador (Right/Left/Bottom; Top no aplica).</summary>
    public DockEdge DockEdge { get; set; } = DockEdge.Right;

    /// <summary>Borde del dock en modo escritorio (los 4 bordes). Separado del de navegador
    /// para que cambiar de modo no pierda la elección de cada uno.</summary>
    public DockEdge DesktopDockEdge { get; set; } = DockEdge.Right;

    /// <summary>
    /// Posición de la pestaña del dock a lo largo de su borde (0 = inicio, 1 = fin, 0.5 = centro).
    /// Clave "{ancla}|{borde}": ancla = "browser" (todas las ventanas del navegador) o el
    /// nombre de dispositivo del monitor en modo escritorio, así cada monitor recuerda la suya.
    /// Dato de esta PC: no se sincroniza.
    /// </summary>
    public Dictionary<string, double> DockHandlePositions { get; set; } = new();

    /// <summary>Posición del botón flotante por monitor en modo escritorio (clave = nombre de
    /// dispositivo). En modo navegador se usan <see cref="ButtonRelX"/>/<see cref="ButtonRelY"/>.
    /// Dato de esta PC: no se sincroniza.</summary>
    public Dictionary<string, RelPoint> DesktopButtonPositions { get; set; } = new();

    /// <summary>Id de la app a abrir automáticamente al iniciar. Vacío = ninguna.</summary>
    public string StartAppId { get; set; } = "";

    /// <summary>Auto-ocultar el botón flotante cuando el mouse está lejos.</summary>
    public bool AutoHide { get; set; } = false;

    /// <summary>Tamaño del dock como escala: 1 = Normal, 0.84 = Medium, 0.69 = Slim.</summary>
    public double DockScale { get; set; } = 1.0;

    /// <summary>Dock: abrir solo al hacer clic en la pestaña (sin despliegue por proximidad).
    /// Excluyente con <see cref="HideDockHandle"/>: sin pestaña no habría forma de abrirlo.</summary>
    public bool DockClickToOpen { get; set; } = false;

    /// <summary>Dock: ocultar la pestaña "‹". El dock sigue desplegándose por proximidad.</summary>
    public bool HideDockHandle { get; set; } = false;

    /// <summary>Ocultar la pestaña del dock / el botón flotante mientras el navegador está en
    /// pantalla completa (ej. un video de YouTube a pantalla completa).</summary>
    public bool HideInFullscreen { get; set; } = true;

    /// <summary>Mostrar contadores de no leídos. Desactivable.</summary>
    public bool ShowBadges { get; set; } = true;

    /// <summary>Modo Lite: optimiza RAM (suspende paneles ocultos, baja memoria,
    /// tope de paneles vivos, apaga autofill). Para equipos con poca memoria.</summary>
    public bool LiteMode { get; set; } = false;

    /// <summary>Reposo ligero: al ocultar un panel baja su nivel de memoria de WebView2 (Low),
    /// sin suspenderlo, así sigue recibiendo notificaciones. Propio del equipo: no se sincroniza.</summary>
    public bool LowMemoryWhenHidden { get; set; } = true;

    /// <summary>Precarga: al detenerse sobre el ícono de una app, su panel se crea encubierto en segundo plano para que aparezca al instante al hacer clic. Usa más memoria. Propio del equipo: no se sincroniza.</summary>
    public bool PreloadPanels { get; set; } = true;

    /// <summary>Las descargas de los paneles se envían al navegador anfitrión (que las baja como descarga normal); si no puede, se guardan en Descargas. Propio del equipo: no se sincroniza.</summary>
    public bool SendDownloadsToBrowser { get; set; } = true;

    /// <summary>Proxy de los paneles: del sistema o manual. Se aplica al reiniciar. Propio del equipo: no se sincroniza.</summary>
    public ProxyMode ProxyMode { get; set; } = ProxyMode.System;

    /// <summary>Servidor del proxy manual (<c>[esquema://]host:puerto</c>), tal como lo escribió el usuario. Propio del equipo: no se sincroniza.</summary>
    public string ProxyServer { get; set; } = "";

    /// <summary>Excepciones del proxy manual separadas por ';'. Propio del equipo: no se sincroniza.</summary>
    public string ProxyBypass { get; set; } = "";

    /// <summary>Animación de apertura de los paneles (Rendimiento). La animación también
    /// le da tiempo a la app para cargar: arranca en paralelo con la carga real.</summary>
    public PanelAnimation PanelAnimation { get; set; } = PanelAnimation.Quick;

    /// <summary>Atajos globales de acciones. Clave = nombre de HotkeyAction.</summary>
    public Dictionary<string, Hotkey> ActionHotkeys { get; set; } = new();

    public List<AppEntry> Apps { get; set; } = new();

    /// <summary>Carpetas para agrupar apps en el menú.</summary>
    public List<AppGroup> Groups { get; set; } = new();

    // ── Cloud Sync (Fase 1) ────────────────────────────────────────

    /// <summary>Proveedor de sync vinculado: "None" (default), "GoogleDrive" u "OneDrive".</summary>
    public string CloudProvider { get; set; } = "None";

    /// <summary>Email/UPN de la cuenta vinculada, para mostrarlo en la UI. Vacío = sin vincular.</summary>
    public string CloudAccount { get; set; } = "";

    // ── Cloud Sync (Fase 2) ────────────────────────────────────────

    /// <summary>Cada cuándo sincronizar automáticamente. Default: al cerrar la app.</summary>
    public Services.CloudSync.SyncInterval SyncInterval { get; set; }
        = Services.CloudSync.SyncInterval.OnAppClose;

    /// <summary>
    /// Journal de metadata de sync (timestamps por Id, tombstones, timestamp global).
    /// Separado de los modelos de dominio.
    /// </summary>
    public Services.CloudSync.SyncJournal SyncJournal { get; set; } = new();

    /// <summary>
    /// Parsea <see cref="CloudProvider"/> al enum de sync sin acoplar el modelo a
    /// la capa de servicios. Valores desconocidos = None.
    /// </summary>
    public static Services.CloudSync.CloudProviderKind ParseProvider(string? value) => value switch
    {
        "GoogleDrive" => Services.CloudSync.CloudProviderKind.GoogleDrive,
        "OneDrive"    => Services.CloudSync.CloudProviderKind.OneDrive,
        _             => Services.CloudSync.CloudProviderKind.None
    };
}
