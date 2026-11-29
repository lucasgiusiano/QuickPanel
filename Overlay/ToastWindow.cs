using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using QuickPanel.Core;
using QuickPanel.Models;
using QuickPanel.Services;

namespace QuickPanel.Overlay;

/// <summary>
/// Una notificación toast: tarjeta flotante en la esquina inferior derecha que NUNCA toma
/// el foco (ShowActivated=false + WS_EX_NOACTIVATE; no se llama Activate/Focus en ningún
/// lado). Es clickeable: un clic en la tarjeta la cierra y el botón de acción opcional
/// ejecuta su callback. El borde de la tarjeta se "consume" como temporizador y se pausa
/// mientras el mouse está encima. El apilado y el posicionamiento los maneja
/// <see cref="ToastService"/>; esta ventana solo sabe moverse (<see cref="MoveTo"/>).
/// </summary>
internal sealed class ToastWindow : Window
{
    /// <summary>Espacio de sombra alrededor de la tarjeta (la ventana es más grande que ella).</summary>
    internal const double Pad = 14;
    internal const double CardWidth = 360;
    /// <summary>Franja transparente extra a la derecha de la ventana: evita que el slide de entrada
    /// (24 DIP desde la derecha) quede recortado por el borde de la ventana. Sin fondo → no captura clics.</summary>
    internal const double SlideExtra = 24;
    private const double Corner = 14;
    private const double Thickness = 2.5;   // grosor del borde-timer

    private readonly Grid _cardHost;
    private readonly Border _card;
    private readonly Rectangle _timer;
    private readonly TranslateTransform _slide = new();
    private readonly Storyboard _sb = new();
    private readonly DoubleAnimation _dashAnim;
    private readonly TimeSpan _duration;
    private readonly Action? _action;
    private readonly bool _animations;

    private bool _closing;
    private bool _timerStarted;
    private bool _placed;
    private bool _cardDown;   // botón izquierdo apretado sobre la tarjeta
    private bool _btnDown;    // botón izquierdo apretado sobre el botón de acción

    /// <summary>Área de trabajo (en píxeles físicos) del monitor donde se creó este toast. Se pasa a DIP
    /// en el servicio con la escala que WPF cree tener para la ventana (ver ToastService.Relayout).</summary>
    public System.Drawing.Rectangle WorkAreaPx { get; set; }

    /// <summary>Nombre de dispositivo del monitor donde se creó (para no mezclar pilas de monitores distintos).</summary>
    public string DeviceName { get; set; } = "";

    /// <summary>Se dispara una sola vez, al empezar a cerrarse (por clic, acción, timer o desalojo).</summary>
    public event Action<ToastWindow>? Dismissed;

    public ToastWindow(ToastKind kind, string title, string? message, TimeSpan duration,
                       string? actionLabel, Action? action)
    {
        _duration = duration;
        _action = action;
        _animations = SettingsService.Current.PanelAnimation != PanelAnimation.Off;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = CardWidth + Pad * 2 + SlideExtra;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Opacity = 0;   // invisible hasta que el servicio lo posicione (PlayIn)
        AutomationProperties.SetName(this, title);

        // Sombra barata (igual que PanelRevealWindow): contornos semitransparentes, sin DropShadowEffect.
        Border ShadowRing(double spread, byte alpha) => new()
        {
            CornerRadius = new CornerRadius(Corner + spread),
            Margin = new Thickness(-spread, -spread + 2, -spread, -spread - 3),
            Background = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0))
        };

        // Color del tipo: recurso de tema (sigue al tema en caliente) o ámbar fijo.
        void Accent(DependencyObject target, DependencyProperty dp)
        {
            switch (kind)
            {
                case ToastKind.Warning:
                    target.SetValue(dp, new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23)));
                    break;
                case ToastKind.Error:
                    ((FrameworkElement)target).SetResourceReference(dp, "Md3Error");
                    break;
                default:
                    ((FrameworkElement)target).SetResourceReference(dp, "Md3Primary");
                    break;
            }
        }

        // ── Contenido ──
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBadge = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };
        Accent(iconBadge, Border.BackgroundProperty);
        var glyph = new TextBlock
        {
            Text = kind switch
            {
                ToastKind.Success => "",
                ToastKind.Warning => "",
                ToastKind.Error => "",
                _ => ""
            },
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnPrimary");
        iconBadge.Child = glyph;
        content.Children.Add(iconBadge);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleBlock = new TextBlock
        {
            Text = title, FontSize = 13, FontWeight = FontWeights.Medium,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis
        };
        titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");
        texts.Children.Add(titleBlock);
        if (!string.IsNullOrWhiteSpace(message))
        {
            var msg = new TextBlock
            {
                Text = message, FontSize = 12, Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                // Máximo 3 líneas: altura de línea fija para que MaxHeight sea exacto.
                LineHeight = 16, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                MaxHeight = 48
            };
            msg.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");
            texts.Children.Add(msg);
        }
        Grid.SetColumn(texts, 1);
        content.Children.Add(texts);

        if (!string.IsNullOrEmpty(actionLabel))
        {
            // Botón propio: Md3TextButton pintaría su hover con el mismo color que la tarjeta.
            var label = new TextBlock
            {
                Text = actionLabel, FontSize = 13, FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Md3Primary");
            var btn = new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(8, 0, 0, 0),
                Background = Brushes.Transparent,   // no null: así también recibe el hit-test
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = label
            };
            AutomationProperties.SetName(btn, actionLabel);
            btn.MouseEnter += (_, _) =>
            {
                // Tinte del color primario actual (se lee al pasar el mouse para respetar el tema).
                var c = Application.Current.TryFindResource("Md3Primary") is SolidColorBrush p
                    ? p.Color : Color.FromRgb(0xB7, 0xBA, 0xF7);
                btn.Background = new SolidColorBrush(Color.FromArgb(0x22, c.R, c.G, c.B));
            };
            btn.MouseLeave += (_, _) => btn.Background = Brushes.Transparent;
            btn.MouseLeave += (_, _) => _btnDown = false;
            btn.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;   // que la tarjeta no lo cuente como su propio apretado
                _btnDown = true;
                _cardDown = false;
            };
            btn.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                // Solo cuenta si se apretó Y soltó sobre el botón.
                if (!_btnDown) return;
                _btnDown = false;
                // Un toast que ya se está cerrando no ejecuta su acción.
                if (_closing) return;
                // Primero se cierra (sale de la pila) y recién después corre la acción: así un
                // toast que la acción abra no se apila contando a este que ya se está cerrando.
                CloseAnimated();
                try { _action?.Invoke(); }
                catch (Exception ex) { DebugLog.Write($"Toast action: {ex.Message}"); }
            };
            Grid.SetColumn(btn, 2);
            content.Children.Add(btn);
        }

        _card = new Border
        {
            Width = CardWidth,
            CornerRadius = new CornerRadius(Corner),
            Padding = new Thickness(14, 12, 14, 12),
            Child = content
        };
        _card.SetResourceReference(Border.BackgroundProperty, "Md3SurfaceContainerHigh");
        AutomationProperties.SetName(_card, title);

        // Borde-timer: Rectangle del mismo tamaño que la tarjeta, encima, sin hit-test.
        // WPF dibuja el trazo sobre el rectángulo achicado t/2 por lado pero con el RadiusX
        // completo; por eso el radio es Corner - t/2: así el borde exterior coincide con la
        // tarjeta (radio Corner).
        _timer = new Rectangle
        {
            IsHitTestVisible = false,
            Fill = Brushes.Transparent,
            RadiusX = Corner - Thickness / 2, RadiusY = Corner - Thickness / 2,
            StrokeThickness = Thickness,
            StrokeDashCap = PenLineCap.Flat
        };
        Accent(_timer, Shape.StrokeProperty);

        _dashAnim = new DoubleAnimation(0, 1, _duration);   // el "To" real se fija al conocer el tamaño
        Storyboard.SetTarget(_dashAnim, _timer);
        Storyboard.SetTargetProperty(_dashAnim, new PropertyPath(Shape.StrokeDashOffsetProperty));
        _sb.Children.Add(_dashAnim);
        _sb.Completed += (_, _) => CloseAnimated();

        // Decisión: el storyboard arranca UNA sola vez, en el primer SizeChanged con tamaño > 0
        // (antes no se conoce el perímetro). Si luego cambia el tamaño, solo se recalcula el
        // DashArray (en unidades de grosor); reiniciar el timer sería peor que un leve desfase.
        _card.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width <= 0 || e.NewSize.Height <= 0) return;
            double L = UpdateDash(e.NewSize);
            if (_timerStarted || _closing) return;
            _timerStarted = true;
            _dashAnim.To = L;
            _sb.Begin(_timer, true);
            if (IsMouseOver) _sb.Pause(_timer);
        };

        _cardHost = new Grid
        {
            // Extra solo a la derecha (ver SlideExtra); alineado a la izquierda para que la tarjeta
            // quede a Pad del borde izquierdo de la ventana.
            Margin = new Thickness(Pad, Pad, Pad + SlideExtra, Pad),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = _slide
        };
        _cardHost.Children.Add(ShadowRing(9, 18));
        _cardHost.Children.Add(ShadowRing(4, 34));
        _cardHost.Children.Add(_card);
        _cardHost.Children.Add(_timer);
        // Clic en la tarjeta: solo cierra si se apretó Y soltó sobre ella (no un arrastre que entra desde afuera).
        _cardHost.MouseLeftButtonDown += (_, _) => _cardDown = true;
        _cardHost.MouseLeftButtonUp += (_, _) =>
        {
            if (!_cardDown) return;
            _cardDown = false;
            CloseAnimated();
        };
        _cardHost.MouseLeave += (_, _) => _cardDown = false;
        Content = new Grid { Children = { _cardHost } };

        // Pausar el timer mientras el mouse está sobre el toast.
        MouseEnter += (_, _) => { if (_timerStarted && !_closing) _sb.Pause(_timer); };
        MouseLeave += (_, _) =>
        {
            _cardDown = false;
            _btnDown = false;
            if (_timerStarted && !_closing) _sb.Resume(_timer);
        };

        // Al cerrarse la ventana se suelta el reloj del storyboard para no retenerlo.
        Closed += (_, _) =>
        {
            try { _sb.Remove(_timer); } catch { /* no estaba iniciado */ }
        };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
            // Sin WS_EX_TRANSPARENT: el toast es clickeable (pero no activable).
            Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex
                | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE));
        };
    }

    /// <summary>Recalcula el patrón de guiones para que un único guion cubra todo el perímetro.
    /// WPF dibuja el trazo del Rectangle sobre el rectángulo achicado t/2 por lado (mide
    /// (w-t) x (h-t)) pero con el RadiusX completo del Rectangle (Corner - t/2), así que el
    /// perímetro usa r' = RadiusX. Devuelve el largo en unidades de grosor.</summary>
    private double UpdateDash(Size size)
    {
        double t = Thickness;
        double r = _timer.RadiusX;
        double perimeter = 2 * ((size.Width - t) + (size.Height - t)) - (8 - 2 * Math.PI) * r;
        double L = perimeter / t;
        _timer.StrokeDashArray = new DoubleCollection { L, L + 4 };
        return L;
    }

    /// <summary>Entrada: desliza 24 DIP desde la derecha con fundido. Sin animación, aparece directo.</summary>
    public void PlayIn(bool animate)
    {
        if (!animate || !_animations) { Opacity = 1; return; }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(200);
        _slide.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(24, 0, dur) { EasingFunction = ease });
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
    }

    /// <summary>Mueve la ventana. La primera vez (o sin animación) asigna directo; las siguientes
    /// animan Top 150 ms partiendo del valor actual para que no salte si había un movimiento en curso.</summary>
    public void MoveTo(double left, double top, bool animate)
    {
        Left = left;
        double current = Top;                    // valor animado actual
        BeginAnimation(TopProperty, null);       // cortar la animación previa
        if (!_placed || !animate || !_animations || double.IsNaN(current) || Math.Abs(current - top) < 0.5)
        {
            Top = top;
            _placed = true;
            return;
        }
        Top = top;                               // valor base final (FillBehavior.Stop vuelve a él)
        BeginAnimation(TopProperty, new DoubleAnimation(current, top, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    /// <summary>Cierre idempotente: avisa al servicio, detiene el timer y se desvanece (150 ms).</summary>
    public void CloseAnimated()
    {
        if (_closing) return;
        _closing = true;

        // Se congela el timer (no Stop: volvería el borde a "lleno" durante el fundido).
        if (_timerStarted) _sb.Pause(_timer);
        Dismissed?.Invoke(this);

        if (!_animations)
        {
            Close();
            return;
        }

        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(150));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }
}
