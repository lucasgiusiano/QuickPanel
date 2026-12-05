using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickPanel.Models;

using QuickPanel.Services;

namespace QuickPanel.Settings;

public partial class AddAppDialog : Window
{
    public AppEntry? Result { get; private set; }

    // IconUrl: ícono explícito para presets cuyo host no sirve un favicon.ico válido
    // y ninguna fuente externa da el correcto (Calendar). null = favicon del host.
    private static readonly (string Name, string Url, string? IconUrl)[] Presets =
    {
        ("WhatsApp", "https://web.whatsapp.com", null),
        ("Gmail",    "https://mail.google.com", null),
        ("Claude",   "https://claude.ai", null),
        ("ChatGPT",  "https://chat.openai.com", null),
        ("Notion",   "https://www.notion.so", null),
        ("Spotify",  "https://open.spotify.com", null),
        ("YouTube",  "https://www.youtube.com", null),
        ("Calendar", "https://calendar.google.com", "https://ssl.gstatic.com/calendar/images/dynamiclogo_2020q4/calendar_31_2x.png"),
        ("Telegram", "https://web.telegram.org", null),
        ("Discord",  "https://discord.com/app", null),
        ("Drive",    "https://drive.google.com", null),
        ("X",        "https://x.com", null),
    };

    // Image de cada preset por clave de ícono, para rellenarlas cuando llegue la descarga.
    private readonly Dictionary<string, List<System.Windows.Controls.Image>> _iconImages = new();

    public AddAppDialog()
    {
        InitializeComponent();
        BuildPresets();
        IconCache.IconUpdated += OnIconUpdated;
        Closed += (_, _) => IconCache.IconUpdated -= OnIconUpdated;
    }

    /// <summary>IconUpdated llega en cualquier hilo: se marshalea a UI.</summary>
    private void OnIconUpdated(string key)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!_iconImages.TryGetValue(key, out var list)) return;
            var img = IconCache.TryGetCached(key);
            if (img == null) return;
            foreach (var i in list) i.Source = img;
        });
    }

    private void BuildPresets()
    {
        foreach (var (name, url, iconUrl) in Presets)
        {
            var border = new Border
            {
                Margin       = new Thickness(4),
                Padding      = new Thickness(10, 8, 10, 8),
                CornerRadius = new CornerRadius(12),
                Background   = (Brush)FindResource("Md3SurfaceContainer"),
                Cursor       = Cursors.Hand
            };

            var sp = new StackPanel { Orientation = Orientation.Horizontal };

            // Siempre por IconCache (nunca descarga en UI): si aún no está, el Image queda
            // vacío y OnIconUpdated lo completa.
            var iconKey = iconUrl ?? AppEntry.FaviconFor(url);
            // Con IconUrl explícita NO se usa Get: dispararía la cadena de fuentes alternativas
            // sobre el host del ícono y podría cachear uno genérico. Se mira la caché y, si no
            // está, Adopt la baja (clave = la propia URL); IconUpdated completa el Image.
            System.Windows.Media.Imaging.BitmapImage? src;
            if (iconUrl != null)
            {
                src = IconCache.TryGetCached(iconUrl);
                if (src == null) IconCache.Adopt(iconUrl, iconUrl);
            }
            else src = IconCache.Get(iconKey);
            var icon = new System.Windows.Controls.Image
            {
                Source            = src,
                Width             = 18,
                Height            = 18,
                Margin            = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            if (!_iconImages.TryGetValue(iconKey, out var imgs))
                _iconImages[iconKey] = imgs = new List<System.Windows.Controls.Image>();
            imgs.Add(icon);
            sp.Children.Add(icon);

            sp.Children.Add(new TextBlock
            {
                Text              = name,
                FontSize          = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground        = (Brush)FindResource("Md3OnSurface")
            });

            border.Child = sp;
            border.MouseLeftButtonUp += (_, _) =>
            {
                // El ícono explícito del preset pasa a ser el de la app (reemplaza lo cacheado).
                if (iconUrl != null) IconCache.Adopt(AppEntry.FaviconFor(url), iconUrl);
                Result       = new AppEntry { Name = name, Url = url, Favicon = AppEntry.FaviconFor(url) };
                DialogResult = true;
            };
            PresetList.Items.Add(border);
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var name = InNombre.Text.Trim();
        var url  = InUrl.Text.Trim();

        if (string.IsNullOrEmpty(url))
        {
            MessageBox.Show(Loc.T("AddApp_NeedUrl"), "QuickPanel", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!url.StartsWith("http://") && !url.StartsWith("https://")) url = "https://" + url;
        if (string.IsNullOrEmpty(name))
        {
            try { name = new Uri(url).Host.Replace("www.", ""); }
            catch { name = url; }
        }

        Result       = new AppEntry { Name = name, Url = url, Favicon = AppEntry.FaviconFor(url) };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
