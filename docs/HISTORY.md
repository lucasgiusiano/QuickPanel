# QuickPanel — Historial de implementaciones

Bitácora de lo que se implementó, de lo más nuevo a lo más viejo. Sirve para entender el
estado actual sin leer todo el `git log`. Una entrada por spec o por cambio suelto
relevante. Las 5 entradas más recientes van completas; las anteriores se condensan en
*Anteriores* (una línea cada una).

**Formato de cada entrada:**

```markdown
## AAAA-MM-DD — Título corto
- **Spec:** docs/specs/NNN-slug/ (o "sin spec")
- **Commits:** hashes, o "sin commit" si todavía no se commiteó
- **Qué cambió:** 2–5 viñetas con el efecto visible o técnico
- **Piezas nuevas:** archivos, servicios, settings y claves de Translations
- **Pendiente:** IDs de ISSUES.md y prueba manual pendiente
```

---

## 2026-12-05 — Los logins en ventana nueva quedan en el panel
- **Spec:** sin spec
- **Commits:** sin commit
- **Qué cambió:**
  - `NewWindowRequested` ya no manda todo al navegador: un link `_blank` a un proveedor de login (`AuthHosts`) se navega en el panel ("Acceder" de Calendar, "Agregar otra cuenta" de Gmail).
  - Un `window.open` con tamaño (popup OAuth) de la app, de un login o en blanco se abre en una ventana de QuickPanel con el mismo perfil, para conservar `window.opener`; se cierra con `window.close()`.
  - `AuthHosts` compara por dominio exacto o subdominio (antes `EndsWith` aceptaba, por ejemplo, `notfacebook.com`).
- **Piezas nuevas:** `AppWindow/AuthPopupWindow.cs`; `AppHostWindow.OnNewWindowRequested` / `IsAuthUrl`. Sin settings ni claves nuevas.
- **Pendiente:** QP-053 (prueba manual).

## 2026-11-29 — Preview nítida, switch de precarga y robustez
- **Spec:** docs/specs/002-lote-preview-y-robustez/
- **Commits:** `5e697b0`
- **Qué cambió:**
  - La preview de apertura se decodifica en píxeles físicos: nítida con escalado (QP-011).
  - "Precargar paneles" se deshabilita con Lite (QP-025); re-clic en un panel visible funde la preview (QP-026).
  - `settings.json` y `lastsync.txt` se escriben con temporal + `File.Move` bajo lock; `Load` limpia temporales huérfanos (QP-047).
  - El entorno de WebView2 se descarta si su navegador muere con falla aunque no haya paneles (QP-020).
- **Piezas nuevas:** `SettingsService.WriteFileAtomic` / `CleanupStaleTemps`, `SettingsWindow.UpdatePreloadEnabled`, `OverlayManager._proxyAppId`.
- **Pendiente:** prueba manual (checklist en `tasks.md`); QP-052.

## 2026-11-29 — Sync al cerrar en Realtime y correcciones menores
- **Spec:** docs/specs/001-sync-cierre-y-menores/
- **Commits:** `c2a0792`
- **Qué cambió:**
  - Realtime sube lo pendiente al salir: `SyncOnCloseAsync` cubre Realtime, espera un sync en curso y retiene el gate durante la subida (`SyncCoreAsync`); `OnExit` lo corre en el pool con tope de 10 s (QP-005).
  - La preview de apertura se corta si el panel o el navegador se minimizan (QP-022).
  - `history.json` corrupto se aparta como `.bad` y se intenta la migración (QP-014).
  - Caché negativa de 5 min para íconos custom locales rotos (QP-007); `OpenStartTs` se limpia al reabrir un panel ya cargado (QP-015).
- **Piezas nuevas:** `CloudSyncService.SyncCoreAsync` (privado). Sin settings ni claves nuevas.
- **Pendiente:** prueba manual (checklist en `tasks.md`); QP-046 a QP-048 y QP-050 (riesgos que señaló la revisión, previos o inocuos).

## nov 2026 — Iteración 3: toast propio, descargas al navegador y proxy
- **Spec:** sin spec (prompt de la iteración 3, antes de este sistema)
- **Commits:** `705d040`
- **Qué cambió:**
  - Toast propio con borde que se consume como timer, apilado y pausa al pasar el mouse.
  - Las descargas de los paneles se entregan al navegador anfitrión por rebote en `127.0.0.1`; fallback a Descargas con toast.
  - Proxy global (Sistema / Manual) con reinicio de la app.
- **Piezas nuevas:** `Services/ToastService.cs`, `Overlay/ToastWindow.cs`, `Services/Downloads/{DownloadBridge,LoopbackFileServer,BrowserLauncher}.cs`, `WebViewEnvironment.BuildArguments()`, `App.RestartAppAsync()`. Settings: `SendDownloadsToBrowser`, `ProxyMode`, `ProxyServer`, `ProxyBypass` (propios del equipo).
- **Pendiente:** QP-029 (prueba en ejecución) y QP-030 a QP-045.

## nov 2026 — Iteración 2: apertura fluida
- **Spec:** sin spec (prompt de la iteración 2)
- **Commits:** `eb2f039`, `a6f3f0a`, `5857447`, `cd09eb3`
- **Qué cambió:**
  - Precalentamiento del entorno de WebView2 al arrancar.
  - Precarga del panel al detenerse sobre un ícono (dock y menú Material); se cierra si no se abre en 90 s.
  - Fundido de la preview de apertura esperando a que el panel real pinte.
  - Texto de "Estilo del menú" actualizado en los 9 idiomas.
- **Piezas nuevas:** setting `PreloadPanels` (propio del equipo); `AppHostWindow.BeginPreload` / `IsPreloading`; `OverlayManager.PreloadApp`.
- **Pendiente:** QP-018 (prueba en ejecución) y QP-019 a QP-028. La tarea 2.5 (una instancia por app) no se hizo: ver D-016.

## nov 2026 — Iteración 1: rendimiento y estabilidad
- **Spec:** sin spec (prompt de la iteración 1)
- **Commits:** `496a713`
- **Qué cambió:**
  - `IconCache` ya no bloquea la UI con la red; caché de fallos; reconstrucciones del dock coalescidas.
  - Guardado diferido (`SaveSoon`) en resize y zoom; historial movido a `history.json`.
  - Capturas de preview cada 30 s, sin apilarse y decodificadas fuera del hilo de UI.
  - Reposo ligero de paneles ocultos; reintentos de carga y manejo de `ProcessFailed`.
  - Mitigación y diagnóstico del cursor que desaparece; `DebugLog` y `PerfLog`.
- **Piezas nuevas:** `Services/HistoryStore.cs`, `Services/DebugLog.cs`; setting `LowMemoryWhenHidden` (propio del equipo).
- **Pendiente:** QP-001 (prueba en ejecución) y QP-002 a QP-017; causa raíz del cursor (QP-002).

## Anteriores
- **1.0.17** — Modo escritorio con dock en 4 bordes y overlays por monitor; asa movible; sección Dock en Configuración; tamaño del dock (Normal / Mediano / Delgado); animación de apertura (Quick / Fancy / Off); sync por equipo (`PreserveDeviceLocal`); switches MD3; editar app; dock solo con clic; ocultar asa y ocultar en pantalla completa; reordenar arrastrando.
- **1.0.16** — Pedido de reseña tras una actualización (la versión 1.0.16.0 quedó quemada en Partner Center por un rechazo; se publicó como 1.0.17.0).
