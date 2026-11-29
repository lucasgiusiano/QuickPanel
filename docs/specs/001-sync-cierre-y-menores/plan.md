# 001 — Plan

## Diagnóstico

**QP-005.** `App.xaml.cs` → `OnExit`: `FlushPending()` llama a `Save()` si había guardado diferido, que dispara `Changed` → `CloudSyncService.OnChangedDebounced` arma un timer de 5 s (`DebounceDelay`). Después, `SyncOnCloseAsync()` retorna sin hacer nada si el intervalo no es `OnAppClose`, y `StopAutoSync()` destruye el timer. Resultado: en Realtime nadie sube. Hay un segundo caso: si el debounce ya disparó y `SyncAsync` está en curso (en el pool, vía `FireAndForget`), el proceso termina y corta la subida. `SyncAsync` toma `_gate` con `WaitAsync(0)`: si está ocupado, devuelve `UpToDate` sin esperar.
Hoy `OnExit` hace `SyncOnCloseAsync().Wait(10 s)` en el hilo de UI. `SyncAsync` usa `ConfigureAwait(false)`, pero el código de los providers (Google/MSAL) arranca en el hilo de UI y podría capturar su contexto: con el hilo bloqueado en `Wait`, la subida no avanzaría y se agotarían los 10 s. Los syncs de fondo ya corren `SyncAsync` en el pool (incluye `SettingsService.Replace`), así que correrlo con `Task.Run` es un camino ya transitado.

**QP-022.** `Core/OverlayManager.cs` → `RevealAsync`: el bucle de espera de `FirstContent` y el chequeo posterior al `Task.Delay(60)` cortan con `win.IsClosed || !win.IsShownToUser`. `IsShownToUser` (`AppHostWindow`) es `IsVisible && !_hidden && !_cloaked`: no mira `WindowState` ni el ancla. `OverlayAnchor.IsMinimized` existe (`IsIconic` en `BrowserAnchor`, `false` en `MonitorAnchor`).

**QP-015.** `OpenStartTs` lo ponen `OverlayManager.OpenApp` (rama sin animación → `ShowAndFocus`) y `RevealAsync`. Solo lo limpia el handler de `NavigationCompleted` en `AppHostWindow`. `_firstContent` es el TCS de la primera carga.

**QP-014.** `Services/HistoryStore.cs` → `Load`: un `catch` vacío ante cualquier excepción y `return`, así que `Migrate()` no corre.

**QP-007.** `Services/IconCache.cs` → `Get`: la rama local llama `Load` (`File.ReadAllBytes` + decodificación) en cada llamada si falla; `_failedUntil` solo lo consulta `RetryInBackground` (claves http).

## Diseño

- **QP-005:**
  - `CloudSyncService.SyncOnCloseAsync` acepta `OnAppClose` o `Realtime`. Antes de mirar `IsDirty`, espera `_gate` (sin tope propio; el tope lo pone el llamador) y lo suelta: así un sync en curso termina y, si dejó todo subido, `IsDirty` ya es false.
  - En `OnExit`, `StopAutoSync()` pasa a llamarse ANTES del sync al cerrar (en las dos ramas), para que el debounce no dispare en paralelo. El sync se lanza con `Task.Run(() => SyncOnCloseAsync()).Wait(10 s)`.
  - Descartado: subir sin merge (`UploadAsync` directo), porque pisaría cambios de la otra PC. Descartado: un `CancellationToken` con 10 s, porque el proceso termina igual y suma superficie.
- **QP-022:** helper local en `RevealAsync`, `bool Gone() => win.IsClosed || !win.IsShownToUser || win.WindowState == WindowState.Minimized || Anchor.IsMinimized;`, usado en los dos chequeos. No se toca `IsShownToUser`, que tiene otros usos (capturas, `OpenApp`).
- **QP-015:** al final de `Reveal` (después del `PerfLog` de "reveal") y de `ShowAndFocus`: `if (_firstContent.Task.IsCompleted) OpenStartTs = 0;`.
- **QP-014:** separar `JsonException` (corrupción real) de los demás errores. Con `JsonException`, `File.Move(HistoryPath, HistoryPath + ".bad", overwrite: true)` y, si el renombrado funciona, `Migrate()`. Si el renombrado falla, o es otra excepción (IO, archivo bloqueado), se mantiene el comportamiento actual: arrancar vacío y no escribir hasta el primer cambio.
- **QP-007:** en `Get`, rama local: si `_failedUntil` tiene la clave vigente, devolver null; si `Load` falla, `_failedUntil[key] = UtcNow + 5 min`; si carga, quitarla. Todo bajo `_lock`. Mismo plazo que los remotos (QP-009, aceptado).

## Archivos
| Archivo | Cambio |
|---|---|
| `Services/CloudSync/CloudSyncService.cs` | `SyncOnCloseAsync`: Realtime + espera del gate |
| `App.xaml.cs` | `OnExit`: `StopAutoSync` antes, sync vía `Task.Run` |
| `Core/OverlayManager.cs` | `RevealAsync`: corte por minimizado |
| `AppWindow/AppHostWindow.xaml.cs` | `Reveal`, `ShowAndFocus`: reset de `OpenStartTs` |
| `Services/HistoryStore.cs` | `Load`: `.bad` + migración |
| `Services/IconCache.cs` | `Get`: caché negativa para claves locales |

## Settings y textos
Ninguno.

## Riesgos y zonas de revisión
- QP-005: que `OnExit` pueda colgarse más de 10 s (la espera del gate queda dentro del `Wait`); que `Task.Run` no meta trabajo WPF fuera del hilo de UI (`Replace` → `DispatcherTimer.Stop`, ya pasa en los syncs de fondo); que la rama `_restarting` siga sin sincronizar; doble liberación del semáforo.
- QP-022: `Anchor` puede estar muerto; `IsIconic` sobre un HWND destruido devuelve false (inocuo).
- QP-014: `Migrate` sobre un `settings.json` sin `History` no hace nada (correcto).
- QP-007: un usuario que arregla el archivo del ícono espera hasta 5 min (aceptable, igual que QP-009).

## Decisiones
Ninguna nueva.
