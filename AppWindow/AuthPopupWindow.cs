using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace QuickPanel.AppWindow;

/// <summary>
/// Ventana emergente para los popups de login (window.open de OAuth: "Continuar con
/// Google", etc.). Se crea en el mismo entorno y perfil que el panel y se entrega como
/// <c>NewWindow</c>: el login usa la sesión del panel y conserva <c>window.opener</c>, así
/// el resultado vuelve a la app en vez de quedar en el navegador.
/// </summary>
internal sealed class AuthPopupWindow : Window
{
    private readonly WebView2 _web = new();

    public AuthPopupWindow(Window owner, CoreWebView2WindowFeatures features)
    {
        Owner = owner; // ventana propia: el panel no se autooculta al activarla
        Title = "QuickPanel";
        // Los px CSS del window.open equivalen a DIPs de WPF.
        Width = features.HasSize ? Math.Max(features.Width, 420) : 500;
        Height = features.HasSize ? Math.Max(features.Height, 520) : 650;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Content = _web;
    }

    /// <summary>Crea el WebView2 con el perfil del panel. Hay que llamarlo después de Show().</summary>
    public async Task<CoreWebView2> InitAsync(CoreWebView2Environment env, string profileName)
    {
        var opts = env.CreateCoreWebView2ControllerOptions();
        opts.ProfileName = profileName;
        opts.IsInPrivateModeEnabled = false;
        await _web.EnsureCoreWebView2Async(env, opts);

        var core = _web.CoreWebView2;
        // window.close() del flujo de login (al terminar) cierra la ventana.
        core.WindowCloseRequested += (_, _) => Close();
        core.DocumentTitleChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(core.DocumentTitle)) Title = core.DocumentTitle;
        };
        // Un popup dentro del popup se abre en esta misma ventana.
        core.NewWindowRequested += (_, ev) =>
        {
            ev.Handled = true;
            if (!string.IsNullOrEmpty(ev.Uri)) core.Navigate(ev.Uri);
        };
        return core;
    }

    protected override void OnClosed(EventArgs e)
    {
        _web.Dispose();
        base.OnClosed(e);
    }
}
