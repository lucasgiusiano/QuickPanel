using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using QuickPanel.Core;
using QuickPanel.Overlay;

namespace QuickPanel.Services;

public enum ToastKind { Info, Success, Warning, Error }

/// <summary>
/// Notificaciones toast propias. Se pueden pedir desde cualquier hilo; todo el trabajo real
/// ocurre en el hilo de UI. Apila hasta <see cref="MaxOpen"/> toasts en la esquina inferior
/// derecha del monitor del cursor (el más nuevo abajo) y nunca roba el foco.
/// </summary>
public static class ToastService
{
    private const int MaxOpen = 3;
    private const double Margin = 16;   // de la tarjeta al borde del área de trabajo
    private const double Gap = 8;       // entre tarjetas

    // Más viejo primero. Solo se toca desde el hilo de UI.
    private static readonly List<ToastWindow> _open = new();

    public static void Show(ToastKind kind, string title, string? message = null,
                            TimeSpan? duration = null, string? actionLabel = null, Action? action = null)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;

        var dur = duration ?? TimeSpan.FromSeconds(action != null ? 8 : 5);
        if (dispatcher.CheckAccess()) ShowCore(kind, title, message, dur, actionLabel, action);
        else dispatcher.BeginInvoke(new Action(() => ShowCore(kind, title, message, dur, actionLabel, action)));
    }

    private static void ShowCore(ToastKind kind, string title, string? message, TimeSpan dur,
                                 string? actionLabel, Action? action)
    {
        ToastWindow? w = null;
        try
        {
            bool animate = SettingsService.Current.PanelAnimation != Models.PanelAnimation.Off;

            // Monitor del cursor; el área de trabajo queda en píxeles físicos y se pasa a DIP en
            // Relayout con la escala que WPF usa para la ventana.
            var screen = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);
            var wa = screen.WorkingArea;   // píxeles físicos

            // Pila por monitor: los toasts de otro monitor se cierran (no se mueven: su escala DIP
            // es distinta). Se sacan de la lista antes para que OnDismissed no reacomode de más.
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                if (_open[i].DeviceName == screen.DeviceName) continue;
                var other = _open[i];
                _open.RemoveAt(i);
                other.CloseAnimated();
            }

            w = new ToastWindow(kind, title, message, dur, actionLabel, action)
            { WorkAreaPx = wa, DeviceName = screen.DeviceName };
            w.Dismissed += OnDismissed;

            // Tope de 3: se desaloja el más viejo (con su fundido normal). Se saca de la lista
            // antes de cerrarlo para que OnDismissed no dispare un reacomodo de más.
            while (_open.Count >= MaxOpen)
            {
                var oldest = _open[0];
                _open.RemoveAt(0);
                oldest.CloseAnimated();
            }
            _open.Add(w);

            // PerMonitorV2: antes de mostrarla se coloca la ventana (aún sin HWND visible) en el
            // monitor destino, así WM_DPICHANGED ocurre invisible y los Left/Top en DIP que asigna
            // Relayout se convierten con el DPI correcto (si no, en DPI mixto queda fuera de pantalla).
            var h = new WindowInteropHelper(w).EnsureHandle();
            Win32.SetWindowPos(h, IntPtr.Zero, wa.Left + wa.Width / 2, wa.Top + wa.Height / 2, 0, 0,
                Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);

            // Se muestra con Opacity 0 (ctor), se mide y se posiciona ANTES de arrancar la
            // entrada, así nunca hay un frame visible en la posición equivocada.
            w.Show();
            w.UpdateLayout();
            Relayout(animate);
            w.PlayIn(animate);
        }
        catch (Exception ex)
        {
            DebugLog.Write($"ToastService.Show: {ex.Message}");
            if (w != null)
            {
                _open.Remove(w);
                try { w.Close(); } catch { /* ya cerrada o sin HWND */ }
                // Reacomodar los restantes para no dejar un hueco.
                if (_open.Count > 0)
                {
                    try { Relayout(true); } catch (Exception ex2) { DebugLog.Write($"ToastService.Relayout: {ex2.Message}"); }
                }
            }
        }
    }

    private static void OnDismissed(ToastWindow w)
    {
        if (_open.Remove(w)) Relayout(animate: true);
    }

    /// <summary>
    /// Acomoda todos desde el más nuevo (abajo) hacia el más viejo (arriba). Usa el monitor del
    /// toast más nuevo: si algún toast quedó en otro monitor, se reacomoda en este (decisión
    /// simple, evita mantener una pila por monitor).
    /// </summary>
    private static void Relayout(bool animate)
    {
        if (_open.Count == 0) return;

        var newest = _open[^1];
        // WPF convierte Left/Top con SU escala para esa ventana; dividir el área física por esa misma
        // escala da la posición física correcta haya llegado o no el WM_DPICHANGED.
        double sc = VisualTreeHelper.GetDpi(newest).DpiScaleX;
        var wa = newest.WorkAreaPx;
        var area = new Rect(wa.Left / sc, wa.Top / sc, wa.Width / sc, wa.Height / sc);
        const double pad = ToastWindow.Pad;
        // La ventana mide SlideExtra más de ancho a la derecha: se descuenta para que la tarjeta
        // (a Pad del borde izquierdo de la ventana) termine a Margin del borde del área de trabajo.
        double left = area.Right - Margin + pad + ToastWindow.SlideExtra
                      - (ToastWindow.CardWidth + pad * 2 + ToastWindow.SlideExtra);
        // Borde inferior de la VENTANA: la tarjeta queda a Margin del borde; la ventana tiene
        // Pad de sombra de más.
        double bottom = area.Bottom - Margin + pad;

        for (int i = _open.Count - 1; i >= 0; i--)
        {
            var w = _open[i];
            double top = bottom - w.ActualHeight;
            w.MoveTo(left, top, animate);
            // La siguiente tarjeta (más arriba) termina Gap por encima del tope de esta tarjeta.
            bottom = top + pad * 2 - Gap;
        }
    }
}
