# 002 — Plan

## Diagnóstico
- **QP-011:** `AppHostWindow.CapturePreviewAsync` decodifica con `DecodePixelWidth = ActualWidth` (DIP). WebView2 captura en píxeles físicos, así que a 150 % se tira un tercio de la resolución.
- **QP-025:** `SettingsWindow` carga `ChkPreload.IsChecked` y `ChkLite.IsChecked` en la inicialización; `Lite_Click` solo guarda. Ya hay un precedente: `ChkSendDownloads.IsEnabled = !desktop`.
- **QP-026:** `OverlayManager.OpenApp` hace `_proxy?.HideNow()` incondicional al principio. Si el panel ya está a la vista (`IsShownToUser`), después va por la rama clásica (`ShowAndFocus`) sin animación nueva, así que la preview desaparece de golpe. `PanelRevealWindow` no guarda de qué app es.
- **QP-047:** `SettingsService.Save` y `Replace` hacen `File.WriteAllText(FilePath, ...)`; `MarkSyncSuccess` también, sobre `LastSyncPath`. `Replace` corre en el pool (syncs de fondo) y `Save` en el hilo de UI: pueden coincidir.
- **QP-020:** `WebViewEnvironment.GetAsync` crea el entorno; solo `AppHostWindow.OnProcessFailed` llama `ResetAsync`. `BrowserProcessExited` salta también ante una salida normal (sin controles); `CoreWebView2BrowserProcessExitedEventArgs.BrowserProcessExitKind` distingue `Normal` de `Failed`. `RestartAppAsync` usa `WaitForBrowserExitAsync`, que se suscribe aparte.

## Diseño
- **QP-011:** leer en el hilo de UI `VisualTreeHelper.GetDpi(this).DpiScaleX` y decodificar a `Math.Round(anchoDip * escala)`.
- **QP-025:** método `UpdatePreloadEnabled()` → `ChkPreload.IsEnabled = ChkLite.IsChecked != true;`, llamado al cargar y en `Lite_Click`. No se cambia `PreloadPanels`.
- **QP-026:** campo `_proxyAppId` en `OverlayManager`, asignado en `RevealAsync` después de `Prepare`. En `OpenApp`: si `_proxy` está visible, `_proxyAppId == app.Id` y el panel existente `IsShownToUser`, `FadeOut()`; si no, `HideNow()` como hoy. El ticket se incrementa igual, así que la animación vieja deja de tocar el proxy.
- **QP-047:** helper privado `WriteFileAtomic(path, text)`: temporal `path + "." + Guid(8) + ".tmp"`, `File.WriteAllText`, `File.Move(tmp, path, overwrite: true)`; si falla, borrar el temporal y relanzar (cada llamador ya tiene su `try`). Usarlo en `Save`, `Replace` y `MarkSyncSuccess`.
- **QP-020:** en `GetAsync`, después de crear y asignar `_env`, suscribir `env.BrowserProcessExited` → si `e.BrowserProcessExitKind == Failed`, `_ = ResetAsync(env)`. `ResetAsync` es condicional y async: no hay deadlock con el gate.
- Descartado (QP-020): resetear con cualquier salida, porque tiraría el entorno precalentado tras cerrar todos los paneles.

## Archivos
| Archivo | Cambio |
|---|---|
| `AppWindow/AppHostWindow.xaml.cs` | `CapturePreviewAsync`: escala de DPI |
| `Settings/SettingsWindow.xaml.cs` | `UpdatePreloadEnabled`, carga y `Lite_Click` |
| `Core/OverlayManager.cs` | `_proxyAppId`, `OpenApp`, `RevealAsync` |
| `Services/SettingsService.cs` | `WriteFileAtomic`; `Save`, `Replace`, `MarkSyncSuccess` |
| `Services/WebViewEnvironment.cs` | `GetAsync`: suscripción a `BrowserProcessExited` |

## Settings y textos
Ninguno.

## Riesgos y zonas de revisión
- QP-020: que el handler no corra antes de asignar `_env`; que no choque con `WaitForBrowserExitAsync` ni con el reset de `OnProcessFailed` (doble reset → el condicional lo absorbe); en qué hilo llega el evento.
- QP-047: `File.Move` con `overwrite` sobre un archivo abierto por otro proceso (antivirus) lanza → hoy se traga igual; que no queden `.tmp` huérfanos.
- QP-026: un `FadeOut` en curso no debe ocultar un proxy que una apertura posterior reusó (`Prepare` corta las animaciones de opacidad).
- QP-011: más memoria por captura (≈ escala²).

## Decisiones
Ninguna nueva.
