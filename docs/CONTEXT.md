# QuickPanel — Contexto del proyecto

Documento de orientación para personas y agentes. Explica qué es QuickPanel, cómo está
armado y qué reglas no se rompen. Es estable: se actualiza solo cuando cambia la
arquitectura, aparece un componente nuevo o se descubre una regla nueva. Lo que pasó en
cada implementación va en [HISTORY.md](HISTORY.md); las decisiones y su porqué, en
[DECISIONS.md](DECISIONS.md); los problemas conocidos, en [ISSUES.md](ISSUES.md).

> Las referencias al código son `Archivo.cs` + método, nunca números de línea. Para ubicar
> algo: `graphify query "<concepto>"`, `graphify explain "<símbolo>"` o
> `graphify path "<A>" "<B>"`. Si algo de este archivo no coincide con el código, manda el
> código: corregí este archivo.

## Qué es

App nativa de Windows (C# / .NET 8, WPF, WebView2, Win32 interop) que ancla paneles con
apps web persistentes (WhatsApp, Gmail, Notion…) al borde de un navegador Chromium o del
escritorio. Se publica en la Microsoft Store como **SidePanel for Browsers**
(9N3Z0WKL8KPN) y en GitHub Releases con instalador Inno Setup. Licencia PolyForm
Noncommercial. Desarrollador único: Lucas.

## Mapa de componentes

| Ubicación | Responsabilidad |
|---|---|
| `App.xaml(.cs)` | Arranque, instancia única (mutex, `--restarted`), bandeja, salida, `RestartAppAsync`. Estilos MD3 globales (`Md3Switch`, `Md3Segment`, …) en `App.xaml`. |
| `Core/EdgeWindowMonitor.cs` | Detecta ventanas del navegador (scan periódico + `SetWinEventHook`) y monitores en modo escritorio; crea y destruye un `OverlayManager` por ancla. |
| `Core/OverlayAnchor.cs` | Abstracción del ancla: `BrowserAnchor` (ventana del navegador) y `MonitorAnchor` (área de trabajo de un monitor). |
| `Core/OverlayManager.cs` | Todo lo de un ancla: dock o botón flotante, paneles por app (`_appWindows`), apertura (`OpenApp`, `RevealAsync`), precarga, no leídos, límite de Lite. |
| `Core/PanelGeometry.cs` | Cálculo puro del rectángulo del panel según borde, lado y ancla. |
| `Core/Win32.cs` | P/Invoke y constantes (DWM cloak, owner, cursor, hooks, monitores, DPI). |
| `AppWindow/AppHostWindow.xaml(.cs)` | Ventana de un panel: hospeda el WebView2, ciclo mostrar/ocultar (`HidePanel`, `ShowCloaked`, `Reveal`), capturas de preview, reintentos y `ProcessFailed`, historial, zoom, resize. |
| `Overlay/DockBarWindow`, `Overlay/FloatingButtonWindow`, `Overlay/MenuWindow` | Los dos estilos de menú: Dock (barra en un borde) y Material (botón flotante + menú). |
| `Overlay/PanelRevealWindow.cs` | Ventana proxy transparente de la animación de apertura (preview cacheada + fundido). |
| `Overlay/IconDragReorder.cs`, `Overlay/AppContextMenu.cs` | Arrastrar para reordenar y menú contextual de los íconos. |
| `Overlay/ToastWindow.cs` + `Services/ToastService.cs` | Toast propio con borde que se consume como timer. |
| `Services/WebViewEnvironment.cs` | `CoreWebView2Environment` compartido; `BuildArguments()` es el ÚNICO lugar donde se arman los argumentos del navegador (proxy, etc.); reset ante caída del navegador. |
| `Services/SettingsService.cs` + `Models/QuickPanelSettings.cs` | Configuración en `%AppData%\QuickPanel\settings.json`; `Save()` y `SaveSoon()` (coalescido para rutas calientes). |
| `Services/HistoryStore.cs` | Historial de URLs por app en `history.json`, local y fuera de Cloud Sync. |
| `Services/CloudSync/*` | Sincronización con Google Drive / OneDrive; `SyncMerger.PreserveDeviceLocal` define qué no viaja entre PCs. |
| `Services/IconCache.cs` | Favicons en memoria y disco; nunca toca la red desde el hilo de UI. |
| `Services/PanelPreviewCache.cs` | Última captura de cada app, global, para la animación de apertura. |
| `Services/Downloads/*` | Descargas enviadas al navegador anfitrión: `DownloadBridge`, `LoopbackFileServer`, `BrowserLauncher`. |
| `Services/DebugLog.cs` | `DebugLog` y `PerfLog`, activos solo con `QUICKPANEL_DEBUG=1`. |
| `Services/Translations.cs` + `Services/Localization.cs` | Textos en 9 idiomas vía `Loc.T("Clave")`. |
| `Services/BrowserService.cs` | Detección del navegador Chromium por defecto. |
| `Services/ReviewPromptService.cs` | Pedido de reseña tras una actualización (solo instalación de Store). |
| `Settings/*` | Ventana de Configuración y diálogos (agregar/editar app, hotkeys, conflictos de sync). |
| `QuickPanel.Package/` | Proyecto `.wapproj` de empaquetado MSIX. Ver [PUBLISHING.md](../PUBLISHING.md). |

## Flujos clave

- **Arranque:** `App.OnStartup` → instancia única → `SettingsService.Load` → `HistoryStore.Load` → `EdgeWindowMonitor` → un `OverlayManager` por ancla. Con "Precargar paneles" y sin Lite, se precalienta el entorno de WebView2 en idle.
- **Abrir un panel:** clic en el ícono → `OverlayManager.OpenApp` → `RevealAsync`: la ventana proxy (`PanelRevealWindow`) anima la preview cacheada mientras el panel real se crea o se muestra encubierto (DWM cloak) → `Reveal` lo descubre → la preview se funde. El panel es usable antes de que termine la animación.
- **Precarga:** detenerse ~150 ms sobre un ícono → `PreloadApp` crea el panel encubierto y sin activar; al terminar la primera carga se oculta; si nadie lo abre en 90 s se cierra.
- **Ocultar:** `HidePanel(reason)` → `Hide()`; con "Reducir memoria de paneles ocultos" baja `MemoryUsageTargetLevel` sin suspender (las notificaciones siguen). El Modo Lite además suspende y limita los paneles vivos.
- **Descargas:** `DownloadStarting` → WebView2 baja a `%TEMP%\QuickPanel\dl\…` con la sesión del panel → `LoopbackFileServer` lo sirve en `127.0.0.1` con token de un solo uso → `BrowserLauncher` abre la URL en el navegador anfitrión → si no la pide en 15 s, va a Descargas con toast.
- **Sync:** `SettingsService.Changed` → `CloudSyncService` según el intervalo → `SyncMerger` hace el merge y `PreserveDeviceLocal` restaura los campos del equipo.

## Invariantes (no romper)

- **Airspace:** el HWND de WebView2 ignora transformaciones, opacidad y clips de WPF. No se anima ni se difumina el panel real: para eso existe la ventana proxy.
- **Owner nativo:** los paneles se asignan a la ventana del navegador con `GWLP_HWNDPARENT`. Si se destruye el owner, Windows destruye el panel.
- **Hilo de UI:** nada de red, disco pesado ni `.GetAwaiter().GetResult()` / `.Result` / `.Wait()` en el hilo de UI. Los objetos WPF solo se tocan desde el hilo de UI (o congelados con `Freeze`).
- **Guardado:** las rutas calientes (resize, zoom, navegación) usan `SettingsService.SaveSoon()`, nunca `Save()` por evento. El historial vive en `HistoryStore`, no en `settings.json`.
- **Campos propios del equipo:** todo ajuste que dependa del hardware, la red o la cuenta va en `SyncMerger.PreserveDeviceLocal` (hoy: proveedor/cuenta/intervalo de sync, Lite, reposo ligero, precarga, descargas, proxy, tamaño del dock, modo de anclaje, monitores y posiciones por monitor).
- **Textos:** todo texto visible por `Loc.T`, con la clave en los 9 idiomas de `Translations.cs`.
- **Argumentos del navegador:** solo en `WebViewEnvironment.BuildArguments()`. Cambiarlos exige reiniciar la app (excepción: si el navegador muere con falla, el entorno se recrea con los argumentos actuales; ver QP-051).
- **Un perfil de WebView2 por app** dentro de un entorno compartido. Cada ancla (ventana del navegador o monitor) tiene sus propios paneles: con varias ventanas, la misma app existe varias veces (ver decisión pendiente en DECISIONS.md).
- **Servidores locales:** solo `127.0.0.1`, validando el encabezado `Host`.
- **Sin paquetes NuGet nuevos.** Sin cambios de versión fuera de una publicación.
- **Versionado MSIX:** el 4.º dígito es 0 y un número usado en Partner Center no se reutiliza. `MyAppVersion` de `installer.iss` iguala a la última versión enviada (sin el 4.º dígito).

## Diagnóstico

- `QUICKPANEL_DEBUG=1` → `%AppData%\QuickPanel\debug.log` (rota a 2 MB): motivo y estado del cursor en cada ocultado, fallas de WebView2 y tiempos `[perf]`. Con el flag encendido, el menú de la bandeja suma entradas de prueba (por ejemplo, los toasts).
- `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS` permite probar flags de Chromium sin tocar código (A/B).
- La UI no se puede probar desde un agente: toda tarea termina con una checklist de prueba manual en Windows.

## Cómo se trabaja

- Proceso de cambios (especificar → planificar → tareas → implementar → cerrar): [specs/README.md](specs/README.md).
- Agentes: `orquestador` (Opus, diagnostica, planifica, mantiene `docs/`), `implementador` (Sonnet, escribe código), `revisor` (Opus, revisa). Definidos en `.claude/agents/`.
- Lucas commitea con GitHub Desktop; los agentes no hacen commit ni push.
