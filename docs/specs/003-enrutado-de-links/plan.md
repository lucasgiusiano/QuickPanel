# 003 — Plan

## Diagnóstico
- `AppHostWindow.InitWebViewAsync` → handler de `NavigationStarting`: ignora redirects y
  no-http(s) (`IsTopLevel`); si `IsSameApp(url)` queda en el panel, si no cancela y
  `OpenInBrowser`.
- `AppHostWindow.IsSameApp`: `IsAuthUrl` o `RootDomain(host) == RootDomain(app host)`;
  ante excepción devuelve true.
- `AppHostWindow.RootDomain`: últimas dos etiquetas → `banco.com.uy` y `tienda.com.uy`
  dan `com.uy` (bug).
- `AppHostWindow.OnNewWindowRequested` (commit `c7c713b`): popup con tamaño y (login,
  blanco o `IsSameApp`) → `AuthPopupWindow`; login → navega en el panel; resto →
  navegador. Un `_blank` a `mail.google.com` (cambio de cuenta de Gmail) va al navegador:
  causa del bug.
- `AuthHosts` incluye `facebook.com` entero.
- `Services/IconCache.cs` tiene otro `RootDomain` independiente; no se toca.

## Diseño
Clasificador puro y estático nuevo, `Core/LinkClassifier.cs` (como `PanelGeometry`):
- `RegistrableDomain(string host)`: minúsculas, sin punto final; IP (`IPAddress.TryParse`)
  o sin punto → host entero. Si hay ≥ 3 etiquetas, la última tiene 2 letras (ccTLD) y la
  anteúltima está en un set de segundo nivel conocido (`com, net, org, gov, gob, edu, ac,
  co, mil, nom, ne, or, go, info, biz, int`) → últimas 3 etiquetas; si no → últimas 2.
- `IsAuthUrl(string url)`: hosts de `AuthHosts` (igualdad o subdominio) salvo
  `facebook.com`, que exige además ruta de login (`/login`, `/dialog/oauth`,
  `/v<num>.<num>/dialog/oauth`, sin distinguir mayúsculas).
- `IsInternal(string url, string appUrl)`: url no absoluta http(s) → false; `IsAuthUrl` →
  true; appUrl inválida → true (ante la duda, no sacar del panel, como hoy); si no,
  compara `RegistrableDomain` sin distinguir mayúsculas.

`AppHostWindow`:
- `NavigationStarting` usa `LinkClassifier.IsInternal(ev.Uri, _app.Url)`.
- `OnNewWindowRequested`: `internal = LinkClassifier.IsInternal(url, _app.Url)`;
  popup con tamaño y (internal o blank) → `AuthPopupWindow` (sin cambios); si no,
  `Handled = true`; internal → `Web.CoreWebView2.Navigate(url)`; no blank → `OpenInBrowser`.
- Se eliminan `IsSameApp`, `RootDomain`, `IsAuthUrl` y `AuthHosts` de `AppHostWindow`.

Descartado: regla `/u/N` (solo Google); host exacto (rompe Slack y logins con varios
subdominios); lista completa de sufijos públicos (pesada, sin NuGet nuevos); reglas por app
(alcance mayor, mejora futura).

## Archivos
| Archivo | Cambio |
|---|---|
| `Core/LinkClassifier.cs` | Nuevo: `RegistrableDomain`, `IsAuthUrl`, `IsInternal`. |
| `AppWindow/AppHostWindow.xaml.cs` | `NavigationStarting` y `OnNewWindowRequested` usan el clasificador; se quitan los helpers viejos. |

## Settings y textos
Ninguno.

## Riesgos y zonas de revisión
- Links `_blank` del mismo dominio base ahora reemplazan el contenido del panel (Meet desde
  Calendar, Docs desde Gmail, "abrir en ventana nueva"). Aceptado por Lucas.
- `Navigate` dentro del handler de `NewWindowRequested`: no debe reentrar ni chocar con
  `NavigationStarting` (la URL ya es interna, así que pasa).
- El set de segundo nivel es heurístico: falsos positivos con dominios reales tipo
  `co.xx` donde `co` sea registrable; falsos negativos con sufijos no listados.
- Popups de login sin tamaño (`window.open(url)`) se navegan en el panel y pueden fallar
  por perder `window.opener` (visto en Ferdium #2538).

## Decisiones
D-018 (nueva, Vigente: aprobada por Lucas).
