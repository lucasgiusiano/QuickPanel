# 004 — Plan

## Diagnóstico (verificado con curl el 2026-12-05)
- `AddAppDialog.BuildPresets` crea `BitmapImage` con `UriSource = AppEntry.FaviconFor(url)`
  sin `IconCache` ni fuentes alternativas. `favicon.ico` de `chat.openai.com` (404),
  `www.notion.so` (404), `discord.com` (404) y `calendar.google.com` (200 con HTML) no son
  imágenes → esos 4 quedan sin ícono.
- Igual patrón de respaldo con `UriSource` directo en `AppHostWindow.LoadIcon` y
  `ManageAppsWindow.LoadIcon`.
- `IconCache.DownloadWithFallback` devuelve la primera respuesta no vacía aunque no sea
  imagen; `Load` falla al decodificar y la cadena no sigue.
- El archivo en `%AppData%\QuickPanel\IconCache` para `https://calendar.google.com/favicon.ico`
  es idéntico (md5) al de DuckDuckGo para `google.com`: DuckDuckGo y Google s2 devuelven el
  ícono del dominio padre para subdominios de Google. Ninguna fuente externa da el de
  Calendar; solo la página con sesión lo declara.
- `IconCache.RootDomain` = últimas dos etiquetas (mismo bug de `com.uy` que tenía el
  enrutado de links).
- Consumidores con `IconUpdated`: `DockBarWindow`, `MenuWindow`, `AppHostWindow` (filtran por
  `IconCache.KeyFor(app)`). `PanelRevealWindow` y `EditAppDialog` leen la caché.

## Diseño
`Services/IconCache.cs`:
- `DownloadWithFallback`: por cada fuente, decodificar (`DecodeFrozen`) antes de aceptar;
  bytes no decodificables → siguiente fuente (sin reintentar la misma).
- `FaviconSources`: `RootDomain` → `LinkClassifier.RegistrableDomain`; borrar `RootDomain`.
- Nuevo `public static void Adopt(string key, string iconUrl)`: en segundo plano descarga
  `iconUrl` (solo http/https; un intento + 1 reintento), valida que decodifique, guarda en
  memoria y disco bajo `key` (reemplazando lo que hubiera), limpia `_failedUntil[key]` y
  dispara `IconUpdated(key)`. Usa `_retrying` para no duplicar trabajo sobre la misma key.
- Nuevo `public static void OfferPageIcon(string key, string pageIconUrl)`: ignora si `key`
  no es http (ícono custom), si `pageIconUrl` no es http(s), o si ya se ofreció para esa key
  en esta sesión (`HashSet` bajo `_lock`). En segundo plano: un GET al `key` (el
  `favicon.ico` del host de la app); si devuelve bytes que decodifican como imagen → no hace
  nada (la app tiene su propio ícono); si no (error HTTP o no-imagen) → `Adopt(key, pageIconUrl)`.

`AppWindow/AppHostWindow.xaml.cs`:
- En `InitWebViewAsync`, suscribir `Web.CoreWebView2.FaviconChanged`: si
  `FaviconUri` no está vacía, y el host (`IdnHost`) de `Web.CoreWebView2.Source` es igual
  (OrdinalIgnoreCase) al `IdnHost` de `_app.Url`, y la app no tiene ícono custom →
  `IconCache.OfferPageIcon(IconCache.KeyFor(_app), FaviconUri)`. El "una vez por sesión" lo
  garantiza `OfferPageIcon`.
- `LoadIcon`: el respaldo con `UriSource` se reemplaza por `IconCache.Get(IconCache.KeyFor(_app))`
  (si es null, no se pone nada; `OnIconUpdated` lo completa).

`Settings/ManageAppsWindow.xaml.cs` → `LoadIcon`: si no hay caché y no es custom, usar
`IconCache.Get(KeyFor(app))` en vez de `UriSource` remoto (el custom sigue con su ruta local).

`Settings/AddAppDialog.xaml.cs`:
- `Presets` pasa a `(string Name, string Url, string? IconUrl)`; Calendar con
  `https://ssl.gstatic.com/calendar/images/dynamiclogo_2020q4/calendar_31_2x.png`; resto null.
- Cada preset muestra `IconCache.Get(IconUrl ?? AppEntry.FaviconFor(url))` en un `Image`
  (Width/Height 18 como hoy) y se suscribe a `IconCache.IconUpdated` para rellenar los que
  llegan después (marshal al hilo de UI; desuscribir en `Closed`).
- Al elegir un preset con `IconUrl`: `IconCache.Adopt(AppEntry.FaviconFor(url), IconUrl)`.

Descartado: listas de íconos empaquetadas (marcas registradas dentro del paquete de Store);
`GetFaviconAsync` de WebView2 (devuelve el ícono reducido, motivo por el que se sacó antes);
adoptar el ícono de la página siempre (rompería apps con `favicon.ico` propio y badges).

## Archivos
| Archivo | Cambio |
|---|---|
| `Services/IconCache.cs` | Validación en la cadena, `RegistrableDomain`, `Adopt`, `OfferPageIcon`; actualizar el comentario de la clase. |
| `AppWindow/AppHostWindow.xaml.cs` | `FaviconChanged` → `OfferPageIcon`; `LoadIcon` sin `UriSource` remoto. |
| `Settings/ManageAppsWindow.xaml.cs` | `LoadIcon` sin `UriSource` remoto. |
| `Settings/AddAppDialog.xaml.cs` | Presets con `IconUrl`, íconos vía `IconCache` + `IconUpdated`, `Adopt` al elegir. |

## Settings y textos
Ninguno.

## Riesgos y zonas de revisión
- Hilos: `IconUpdated` llega en cualquier hilo; el diálogo debe marshalear y desuscribirse.
  `FaviconChanged` llega en UI; `OfferPageIcon` no debe bloquear.
- `Adopt` reemplaza una entrada existente de `_cache`: los `BitmapImage` viejos siguen
  congelados, no hay problema de hilos.
- Favicons dinámicos: Calendar muestra la fecha del primer panel de la sesión; apps con punto
  de no leídos en el favicon y sin `favicon.ico` propio pueden capturar el punto.
- Carrera `Preload`/`RetryInBackground` vs `Adopt` sobre la misma key: el último que escribe
  gana; `Adopt` debe respetar `_retrying` para no pisarse.
- `FaviconUri` puede ser SVG (WPF no lo decodifica) → `Adopt` lo descarta.

## Decisiones
D-019 (nueva, Vigente: aprobada por Lucas).
