# QuickPanel — Registro de bugs, riesgos y pendientes

Fuente única de verdad para problemas conocidos y trabajo pendiente. Lo leen personas y
agentes (orquestador / implementador / revisor) antes de tocar un área.

## Cómo usar este archivo

- **Antes de trabajar en un área**, buscá su etiqueta en el índice (`[icons]`, `[webview]`,
  etc.) y leé las entradas abiertas: pueden cambiar cómo conviene implementar.
- **Al encontrar un problema** que no vas a arreglar ahora, agregá una entrada con el
  siguiente ID libre y una fila en el índice. No lo dejes solo en un comentario o en el chat.
- **Al resolver una entrada**, cambiá su estado a `Resuelto`, agregá `Resuelto en: <hash>`
  y movela a la sección *Resueltos* (no la borres: el contexto sirve).
- **Referencias de código**: `Archivo.cs` + nombre de método, NO números de línea (cambian
  con cada edición). Ubicá el código con `graphify query "<método>"` o Grep.
- Una entrada = un problema. Si al investigar resulta ser dos, partila.
- Si una iteración nueva genera muchas entradas, agrupalas en el índice con una línea
  `**Iteración N**` para saber de dónde salió cada una.

### Campos de cada entrada

| Campo | Contenido |
|---|---|
| **Estado** | `Abierto` · `Por verificar` (sospecha sin confirmar en ejecución) · `Aceptado` (conocido; se decidió no arreglar, con el porqué) · `Resuelto` |
| **Severidad** | `Alta` (pérdida de datos, cuelgue, crash) · `Media` (comportamiento visible incorrecto) · `Baja` (cosmético, diagnóstico, borde raro) |
| **Área** | Etiqueta |
| **Origen** | Iteración/tarea o commit donde apareció |
| **Dónde** | Archivos y métodos |
| **Síntoma** | Qué ve el usuario o qué sale mal |
| **Causa** | Por qué pasa (o hipótesis, marcada como tal) |
| **Cómo reproducir** | Pasos concretos |
| **Solución propuesta** | Cambio mínimo sugerido; restricciones y alternativas descartadas |
| **Cómo verificar** | Qué comprobar después del arreglo |

### Etiquetas de área

`[icons]` IconCache, dock y menú · `[settings]` SettingsService y guardado · `[history]`
HistoryStore · `[sync]` CloudSync · `[webview]` AppHostWindow / WebViewEnvironment ·
`[preview]` capturas y animación de apertura · `[cursor]` cursor y foco al ocultar ·
`[i18n]` Translations · `[diag]` DebugLog / PerfLog · `[edge]` EdgeWindowMonitor ·
`[toast]` ToastService / ToastWindow · `[downloads]` Services/Downloads (DownloadBridge,
LoopbackFileServer, BrowserLauncher) · `[proxy]` proxy y reinicio (WebViewEnvironment,
App.RestartAppAsync) · `[tooling]` agentes, hooks y configuración de `.claude/`.
Si hace falta una etiqueta nueva, agregala a esta lista.

### Diagnóstico disponible

Con la variable de entorno `QUICKPANEL_DEBUG=1` la app escribe
`%AppData%\QuickPanel\debug.log` (rota a `debug.log.1` al pasar 2 MB). Registra el motivo
y el estado del cursor en cada ocultado de panel, las fallas de procesos de WebView2 y
tiempos `[perf]` (apertura de panel, `SettingsService.Save` > 5 ms, `RebuildApps`,
`Relayout`, descargas de favicon). Usalo para confirmar las entradas `Por verificar`.

---

## Índice

**Iteración 1** (commit `496a713`)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-001 | Por verificar | Alta | todas | Iteración 1 sin prueba en ejecución |
| QP-002 | Abierto | Media | [cursor] | Causa raíz del cursor que desaparece al ocultar un panel |
| QP-003 | Por verificar | Media | [cursor] | El teclado podría no volver al WebView2 al reabrir un panel minimizado |
| QP-004 | Abierto | Baja | [i18n] | Traducciones de `Settings_LowMemoryHidden*` sin revisar |
| QP-005 | Resuelto (sin probar) | Media | [sync] | En modo Realtime, el último cambio antes de cerrar no se sube |
| QP-006 | Abierto | Baja | [icons] | Íconos custom en rutas de red se leen en el hilo de UI |
| QP-007 | Resuelto (sin probar) | Baja | [icons] | Ícono custom roto se relee en cada rebuild |
| QP-008 | Aceptado | Baja | [icons] | EditAppDialog no se actualiza cuando llega el ícono |
| QP-009 | Aceptado | Baja | [icons] | Un ícono que falló no se reintenta durante 5 minutos |
| QP-010 | Aceptado | Baja | [icons] | Íconos que llegan con el mouse apretado esperan a soltar |
| QP-011 | Resuelto (sin probar) | Baja | [preview] | Captura de preview algo borrosa con escalado > 100 % |
| QP-012 | Abierto | Baja | [webview] | Volver la red no reintenta fallas de primera carga no listadas |
| QP-013 | Aceptado | Baja | [cursor] | ReleaseCapture no alcanza capturas de otro hilo/proceso |
| QP-014 | Resuelto (sin probar) | Baja | [history] | history.json corrupto descarta el historial sin migrar |
| QP-015 | Resuelto (sin probar) | Baja | [diag] | `OpenStartTs` viejo infla el tiempo de `first-navigation-completed` |
| QP-016 | Aceptado | Baja | [settings] | `LowMemoryWhenHidden` no afecta a paneles ya ocultos |
| QP-017 | Aceptado | Baja | [cursor] | Empujón del cursor recortado en bordes / salto entre monitores |

**Iteración 2** (commits `eb2f039`, `a6f3f0a`, `5857447`, `cd09eb3`)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-018 | Por verificar | Alta | [webview] [preview] | Iteración 2 sin prueba en ejecución |
| QP-019 | Por verificar | Media | [webview] | Un clic sobre un panel precargado (encubierto) podría ir al panel y robar el foco |
| QP-020 | Resuelto (sin probar) | Baja | [webview] | Entorno de WebView2 precalentado sin paneles: si muere su navegador no se descarta |
| QP-021 | Abierto | Baja | [i18n] | Traducciones de `Settings_PreloadPanels*` y `Settings_MenuStyleDesc` sin revisar |
| QP-022 | Resuelto (sin probar) | Baja | [preview] | Minimizar sin pasar por `HidePanel` (Win+D) deja la preview hasta 1,5 s |
| QP-023 | Aceptado | Baja | [webview] | Una precarga no abierta muestra su badge de no leídos |
| QP-024 | Aceptado | Baja | [webview] | Precarga interrumpida antes de mostrarse y con carga colgada queda viva y bloquea otras |
| QP-025 | Resuelto (sin probar) | Baja | [settings] | "Precargar paneles" habilitado con Lite; el precalentamiento se decide solo al arrancar |
| QP-026 | Resuelto (sin probar) | Baja | [preview] | Re-clic en el mismo ícono durante la espera corta la preview sin fundido |
| QP-027 | Aceptado | Baja | [preview] | Preview desalineada si el panel se mueve durante la espera |
| QP-028 | Aceptado | Baja | [preview] | Sondeo de 50 ms deja `Task.Delay` sin cancelar |

**Iteración 3** (commit `705d040`; tareas 3.1 toast, 3.2 descargas al navegador, 3.3 proxy)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-029 | Por verificar | Alta | [toast] [downloads] [proxy] | Iteración 3 sin prueba en ejecución |
| QP-030 | Por verificar | Media | [toast] | Posición del toast con monitores de DPI distinto sin probar en hardware |
| QP-031 | Por verificar | Media | [downloads] | Cerrar un panel con una descarga en curso puede perderla o dejar restos en %TEMP% |
| QP-032 | Por verificar | Media | [proxy] [webview] | Reinicio: el navegador viejo de WebView2 podría seguir vivo al crear el entorno nuevo |
| QP-033 | Abierto | Baja | [downloads] | Con varios perfiles de Chromium la descarga va al último perfil usado |
| QP-034 | Abierto | Baja | [proxy] | Proxy con usuario y contraseña no soportado |
| QP-035 | Abierto | Baja | [settings] | Importar settings pisa los campos propios del equipo |
| QP-036 | Abierto | Baja | [i18n] | Traducciones de las claves de la iteración 3 sin revisar |
| QP-037 | Aceptado | Media | [downloads] | Al salir, un movimiento a Descargas de más de 3 s puede cortarse |
| QP-038 | Aceptado | Baja | [downloads] | "Guardar como" cancelado en el navegador: el archivo cae igual en Descargas |
| QP-039 | Aceptado | Baja | [downloads] | El servidor da por enviado el archivo apenas lo entrega al kernel |
| QP-040 | Aceptado | Baja | [downloads] | Respuestas de error sin leer el cuerpo pueden terminar en RST |
| QP-041 | Aceptado | Baja | [toast] | El borde-timer no reajusta su duración si la tarjeta cambia de tamaño |
| QP-042 | Aceptado | Baja | [toast] | El deslizamiento de entrada asoma ~8 DIP fuera del área de trabajo |
| QP-043 | Aceptado | Baja | [toast] | La sombra semitransparente es clickeable y cierra el toast |
| QP-044 | Aceptado | Baja | [proxy] | Un host DNS con etiqueta "0x…" se rechaza |
| QP-045 | Aceptado | Baja | [proxy] | Si el reinicio vuelve sin salir, "Reiniciar ahora" queda deshabilitado |

**Iteración 4** (spec `001-sync-cierre-y-menores`, commit `c2a0792`)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-046 | Por verificar | Baja | [sync] | Google sin token guardado abre el navegador al sincronizar y retiene el gate (el cierre espera 10 s) |
| QP-047 | Resuelto (sin probar) | Baja | [settings] | `settings.json` se escribe sin temporal: cortar el proceso a mitad lo trunca |
| QP-048 | Abierto | Baja | [sync] | Un `Save` entre la serialización y `ClearDirty` deja el cambio sin subir hasta el próximo arranque |
| QP-049 | Resuelto (sin probar) | Media | [tooling] | El hook `restrict-to-docs.ps1` bloquea al implementador y rutas válidas de `docs/` |
| QP-050 | Abierto | Baja | [sync] | `StartAutoSync` del sync de arranque puede rearmar timers después del cierre |

**Iteración 5** (spec `002-lote-preview-y-robustez`, commit `5e697b0`)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-051 | Aceptado | Baja | [webview] [proxy] | Tras una caída del navegador, el entorno nuevo aplica el proxy pendiente sin reiniciar |
| QP-052 | Por verificar | Baja | [webview] | `OnProcessFailed` resetea el entorno quizás antes de liberar el UserDataFolder |

**Cambio suelto** (logins en el panel, commit `c7c713b`)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-053 | Por verificar | Media | [webview] | Logins abiertos en ventana nueva quedan en el panel: sin prueba en ejecución |

**Spec 003** (`003-enrutado-de-links`, commit `404658f`)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-054 | Abierto | Media | [webview] | Popup de login abierto con `window.open` sin tamaño se navega en el panel y pierde `window.opener` |
| QP-055 | Aceptado | Baja | [webview] | Con la URL de la app inválida, todo link `_blank` http(s) se abre en el panel |
| QP-056 | Aceptado | Baja | [webview] | Dominio base heurístico: `*.github.io` y sufijos no listados se agrupan mal |

**Spec 004** (`004-iconos-correctos`, commit `41ad634`)

| ID | Estado | Sev. | Área | Título |
|---|---|---|---|---|
| QP-057 | Por verificar | Media | [icons] | Íconos correctos (spec 004): sin prueba en ejecución |
| QP-058 | Aceptado | Baja | [icons] | El ícono adoptado de la página queda fijo en disco y no se revierte |
| QP-059 | Aceptado | Baja | [icons] | Apps que redirigen a otro host (ChatGPT) nunca adoptan el ícono de la página |
| QP-060 | Abierto | Baja | [icons] | `AppHostWindow.LoadIcon` lee el ícono custom en el hilo de UI |

---

## Entradas abiertas

### QP-001 — Iteración 1 sin prueba en ejecución
- **Estado:** Por verificar · **Severidad:** Alta · **Área:** todas · **Origen:** iteración 1
- **Dónde:** commit `496a713` (Improve panel performance and WebView2 resilience).
- **Síntoma:** las tareas 1.1–1.8 compilan y pasaron revisión de código, pero nadie las
  ejecutó.
- **Cómo verificar:** recorrer esta checklist. Cada fallo → entrada nueva con su ID. Si
  pasa todo, marcar Resuelto.
  - [ ] Red cortada + app sin ícono en caché: abrir/cerrar el dock y una carpeta del menú no congela la UI; al volver la red aparece el ícono.
  - [ ] Apretar o arrastrar un ícono mientras llega una descarga: no se pierde el clic ni el drop.
  - [ ] Navegar en Gmail/Notion/YouTube: no cambia la fecha de `settings.json` ni dispara sync; `history.json` se actualiza ~3 s después.
  - [ ] Redimensionar un panel: `settings.json` se escribe una vez ~1 s después de soltar; redimensionar y salir enseguida por la bandeja conserva el ancho.
  - [ ] Primer arranque con la versión nueva: el menú de historial muestra las URLs previas; existe `history.json` y `settings.json` ya no tiene `"History"`.
  - [ ] Cambiar la URL de una app a otro host vacía su historial.
  - [ ] Sin picos periódicos de CPU cada 4 s; abrir un panel, esperar ~5 s, cerrar y reabrir: la animación muestra la última captura.
  - [ ] Tocar un `mailto:` en Gmail no detiene las capturas.
  - [ ] Ocultar un panel baja el working set de su renderer; WhatsApp oculto sigue actualizando no leídos.
  - [ ] Arrancar sin red: el panel se recupera solo al volver la conexión.
  - [ ] Matar un `msedgewebview2` de renderizado: el panel recarga. Matar el principal: los paneles se cierran y reabrirlos funciona.
  - [ ] Cerrar un panel mientras carga no muestra "WebView2 falló".
  - [ ] Con un panel abierto, escribir en Configuración y ocultar el panel por hotkey: el TextBox no pierde el foco.
  - [ ] Con `QUICKPANEL_DEBUG=1` aparecen las líneas `HidePanel` y `[perf]`; sin la variable no se crea `debug.log`.
  - [ ] Los badges de no leídos del dock se actualizan; el panel sigue a la ventana del navegador al moverla.

### QP-002 — Causa raíz del cursor que desaparece al ocultar un panel
- **Estado:** Abierto · **Severidad:** Media · **Área:** [cursor] · **Origen:** tarea 1.6
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `HidePanel`, `CheckCursorAfterHideAsync`.
- **Síntoma:** a veces el cursor queda invisible después de ocultar un panel.
- **Causa (hipótesis, sin confirmar):** lo oculta algo del panel (`cursor:none` de la
  página, u "ocultar puntero mientras se escribe" de Windows) y al ocultar la ventana nadie
  lo vuelve a mostrar.
- **Estado actual:** hay una **mitigación**, no un arreglo: 60 ms después de `Hide()`, si
  `GetCursorInfo` dice que no está visible, se mueve el cursor 1 px y se lo devuelve.
- **Cómo investigar:** correr con `QUICKPANEL_DEBUG=1` hasta que ocurra y leer `debug.log`.
  Comparar `cursorFlags` de la línea `HidePanel ...` (antes de ocultar) con el chequeo
  posterior ("cursor oculto tras Hide"). Anotar `reason` y la app.
  - Flags = 0 **antes** de ocultar → lo ocultó la página o Windows mientras se escribía.
  - Visible antes y oculto después → lo causa el propio ocultado.
- **Solución propuesta:** decidir con los datos del log. **No usar `ShowCursor`** (es un
  contador global y se desbalancea). Si la mitigación funciona siempre, documentarlo y pasar
  a Aceptado.
- **Cómo verificar:** el log muestra "cursor tras empujón flags=1" en los casos ocultos.

### QP-003 — El teclado podría no volver al WebView2 al reabrir un panel minimizado
- **Estado:** Por verificar · **Severidad:** Media · **Área:** [cursor] · **Origen:** tarea 1.6
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `HidePanel` (`Keyboard.ClearFocus()` si
  `IsKeyboardFocusWithin`), `ShowAndFocus`, `Reveal`.
- **Síntoma posible:** minimizar con el botón, reabrir y escribir sin hacer clic → las
  teclas no llegan a la página.
- **Causa (hipótesis):** `ClearFocus` limpia el foco lógico de WPF; `ShowAndFocus` y
  `Reveal` solo llaman `Activate()`, no `Web.Focus()`.
- **Cómo reproducir:** lo de arriba, en una app con un campo de texto enfocado (ej. WhatsApp).
- **Solución propuesta:** `Web.Focus()` al final de `ShowAndFocus` y `Reveal`. Alternativa:
  no llamar `ClearFocus` con el motivo `minimize`.
- **Cómo verificar:** reabrir y escribir sin clic funciona tras minimize, hotkey y deactivated.

### QP-004 — Traducciones de `Settings_LowMemoryHidden*` sin revisar
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [i18n] · **Origen:** tarea 1.4
- **Dónde:** `Services/Translations.cs`, claves `Settings_LowMemoryHidden` y
  `Settings_LowMemoryHiddenDesc`.
- **Síntoma:** los 7 idiomas distintos de inglés y español los tradujo un agente sin revisión.
- **Solución propuesta:** revisarlos con alguien que hable cada idioma; mantener el largo y
  el estilo de `Settings_LiteMode*`.

### QP-006 — Íconos custom en rutas de red se leen en el hilo de UI
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [icons] · **Origen:** revisión tarea 1.1
- **Dónde:** `Services/IconCache.cs` → `Get` (rama no-http) → `Load` → `File.ReadAllBytes`.
- **Síntoma posible:** si `IconPath` es UNC (`\\server\...`) o está en una unidad de red
  lenta, el dock se congela al redibujar.
- **Solución propuesta:** tratar las rutas `\\...` o de unidades con
  `DriveInfo.DriveType == Network` como remotas (caché + `RetryInBackground`).

### QP-012 — Volver la red no reintenta fallas de primera carga no listadas
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [webview] · **Origen:** tarea 1.5
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `IsRetryableNetError`, `_netFailed`,
  `OnNetworkAvailabilityChanged`.
- **Síntoma:** si la primera carga falla con un error de red fuera de la lista
  (ServerUnreachable, Timeout, ConnectionReset, Disconnected, CannotConnect,
  HostNameNotResolved), el panel queda con error aunque vuelva la conexión.
- **Restricción:** **no** agregar `ConnectionAborted` (lo devuelven `mailto:`/`tel:` y
  recargaría la página) ni `OperationCanceled` (navegaciones que el panel manda al navegador).
- **Solución propuesta:** registrar con DebugLog los `WebErrorStatus` reales y ampliar la
  lista con evidencia.

### QP-018 — Iteración 2 sin prueba en ejecución
- **Estado:** Por verificar · **Severidad:** Alta · **Área:** [webview] [preview] · **Origen:** iteración 2
- **Dónde:** commits `eb2f039` (2.1 PreloadPanels + precalentamiento), `a6f3f0a` (2.2 precarga al pasar el mouse), `5857447` (2.3 fundido de la preview), `cd09eb3` (2.4 texto de "Estilo del menú").
- **Síntoma:** las tareas 2.1–2.4 compilan y pasaron revisión de código, pero nadie las ejecutó.
- **Cómo verificar:** recorrer esta checklist. Cada fallo → entrada nueva con su ID. Si pasa todo, marcar Resuelto.
  - [ ] Con "Precargar paneles" encendido y Lite apagado, recién iniciada la app, el primer panel abre más rápido que antes.
  - [ ] Con el switch apagado o Lite encendido (y reinicio), pasar el mouse sobre un ícono no precarga nada.
  - [ ] Detenerse 150 ms sobre un ícono del Dock: el navegador conserva el foco (se puede seguir escribiendo en la barra de direcciones) y el dock no queda desplegado.
  - [ ] Después de eso, clic en el ícono: el panel aparece ya cargado, sin la pantalla de carga de la app (probar WhatsApp y Gmail).
  - [ ] Clic durante la precarga (apenas pasado el mouse): el panel se abre y no se oculta solo después.
  - [ ] Precargar sin abrir y esperar > 90 s: el panel se cierra (bajan los procesos de WebView2).
  - [ ] Precargar, abrir y cerrar antes de 90 s; esperar más: no se cierra.
  - [ ] Pasar el mouse rápido por varios íconos no precarga ninguno; arrastrar un ícono para reordenar tampoco.
  - [ ] Lo mismo en modo Material (menú): precargar no cierra el menú.
  - [ ] Con animación Quick y Fancy, abrir una app no abierta antes: sin destello blanco; fundido continuo (~220 ms Quick, ~300 ms Fancy).
  - [ ] Abrir otra app a mitad del fundido: sin restos ni parpadeos.
  - [ ] Abrir un panel y, antes de que termine la animación, minimizarlo o hacer clic en el navegador: la preview desaparece enseguida.
  - [ ] Configuración: el texto de "Estilo del menú" está actualizado y "Precargar paneles" aparece en Rendimiento, separado del Modo Lite (español e inglés).

### QP-019 — Un clic sobre un panel precargado (encubierto) podría ir al panel y robar el foco
- **Estado:** Por verificar · **Severidad:** Media · **Área:** [webview] · **Origen:** revisión tarea 2.2
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `BeginPreload`, `FinishPreload` (el panel queda mostrado y encubierto con DWM cloak hasta 3 s después de la primera navegación, o hasta 90 s si la carga no termina).
- **Síntoma posible:** durante la precarga, un clic en la página del navegador, en la zona donde va a aparecer el panel, lo recibe el panel invisible y le roba el foco al navegador.
- **Causa (hipótesis):** no está confirmado si DWM excluye las ventanas encubiertas del hit-testing. Antes de la precarga el panel solo estaba encubierto ~300 ms y tapado por la preview (WS_EX_TRANSPARENT).
- **Cómo reproducir:** precargar una app lenta y hacer clic en la página donde va a aparecer el panel; o mirar `WindowFromPoint` con Spy++.
- **Solución propuesta:** si se confirma, agregar `WS_EX_TRANSPARENT | WS_EX_LAYERED` durante la precarga y sacarlos en `TakeOverFromPreload`. Cuidado: LAYERED sobre una ventana con WebView2 (AllowsTransparency=false) puede romper el render; probar antes. Alternativa: precargar fuera de pantalla y re-anclar en `TakeOverFromPreload`.
- **Cómo verificar:** el clic llega al navegador durante la precarga.

### QP-021 — Traducciones de `Settings_PreloadPanels*` y `Settings_MenuStyleDesc` sin revisar
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [i18n] · **Origen:** tareas 2.1 y 2.4
- **Dónde:** `Services/Translations.cs`, claves `Settings_PreloadPanels`, `Settings_PreloadPanelsDesc` y `Settings_MenuStyleDesc`.
- **Síntoma:** los 7 idiomas distintos de inglés y español los tradujo un agente sin revisión. En fr/ja/zh la puntuación ("Dock :", "Dock:", "Dock：") sigue a la clave vecina `Settings_AnchorDesc`.
- **Solución propuesta:** revisarlos con alguien que hable cada idioma.

### QP-029 — Iteración 3 sin prueba en ejecución
- **Estado:** Por verificar · **Severidad:** Alta · **Área:** [toast] [downloads] [proxy] · **Origen:** iteración 3
- **Dónde:** tareas 3.1 (`Services/ToastService.cs`, `Overlay/ToastWindow.cs`), 3.2 (`Services/Downloads/*`, `AppWindow/AppHostWindow.xaml.cs` → `InitWebViewAsync`, switch `ChkSendDownloads` en `Settings/SettingsWindow`), 3.3 (`Services/WebViewEnvironment.cs` → `BuildArguments`, `App.xaml.cs` → `RestartAppAsync`/`OnStartup`, bloque Proxy en `Settings/SettingsWindow`). Commit: `705d040`.
- **Síntoma:** compila con 0 advertencias y pasó revisión de código (con pasada de seguridad en 3.2 y 3.3), pero nadie la ejecutó. El servidor loopback se probó con un programa descartable (403/405/404/HEAD/GET+410/TryUnregister/Shutdown/MIME), no dentro de la app.
- **Cómo verificar:** recorrer esta checklist. Cada fallo → entrada nueva con su ID. Si pasa todo, marcar Resuelto.
  - [ ] Con `QUICKPANEL_DEBUG=1`, bandeja → "Probar notificaciones": se ven los 4 tipos en tema claro y oscuro; se apilan hasta 3 (el más viejo se va al llegar el cuarto); el borde se consume y se pausa con el mouse encima; el botón de acción se ve y responde.
  - [ ] Cerrar un toast del medio: los de arriba bajan. Escribiendo en otra app mientras aparecen, nunca se pierde el foco.
  - [ ] Con la animación de paneles en Off, los toasts entran y salen sin animación (el borde igual se consume).
  - [ ] Descargar un archivo desde un panel en modo navegador: aparece en la lista de descargas del navegador anfitrión y en su carpeta Descargas; `%TEMP%\QuickPanel\dl` queda vacía.
  - [ ] Bandeja → "Probar rebote de descarga": el navegador por defecto baja `quickpanel-prueba.bin`.
  - [ ] Con el navegador cerrado (o bloqueando la URL), a los 15 s aparece "No se pudo enviar al navegador. Guardado en Descargas" y "Mostrar" abre el Explorador con el archivo seleccionado.
  - [ ] Con "Enviar descargas al navegador" apagado, o en modo escritorio (switch deshabilitado), la descarga se comporta como antes.
  - [ ] Cancelar una descarga en la página / descarga con error de red: toast de error con el motivo y sin restos en %TEMP%.
  - [ ] Salir de la app durante una descarga: el archivo termina en Descargas.
  - [ ] Proxy Manual con valor inválido: muestra el error y no se guarda. Pasar a Sistema con un valor manual inválido: el error se oculta y "Reiniciar ahora" queda usable.
  - [ ] Proxy Manual válido + "Reiniciar ahora": la app reinicia una sola vez, sin instancias colgadas, y el tráfico de los paneles pasa por el proxy (página que muestre la IP). Volver a Sistema + reiniciar restablece el comportamiento.
  - [ ] Con Cloud Sync, `ProxyMode`/`ProxyServer`/`ProxyBypass` y `SendDownloadsToBrowser` no viajan a la otra PC.
  - [ ] Con `QUICKPANEL_DEBUG=1`, `debug.log` muestra `WebView2 args: '...'` con los argumentos efectivos.

### QP-030 — Posición del toast con monitores de DPI distinto sin probar en hardware
- **Estado:** Por verificar · **Severidad:** Media · **Área:** [toast] · **Origen:** revisión tarea 3.1
- **Dónde:** `Services/ToastService.cs` → `ShowCore` (EnsureHandle + `Win32.SetWindowPos` al monitor destino antes de `Show`), `Relayout` (área en DIP = `WorkAreaPx` / `VisualTreeHelper.GetDpi(newest).DpiScaleX`).
- **Síntoma posible:** con primario y secundario a escalas distintas, el toast aparece corrido o fuera de pantalla.
- **Causa:** la app es PerMonitorV2 y WPF convierte Left/Top con el DPI que cree tener la ventana. El arreglo divide por esa misma escala, así que debería funcionar aunque no llegue `WM_DPICHANGED`, pero no se probó.
- **Cómo reproducir:** primario 150 % + secundario 100 %; cursor en cada monitor; "Probar notificaciones".
- **Solución propuesta (si falla):** posicionar en `Relayout` con `SetWindowPos` en píxeles físicos en lugar de Left/Top (animando con un timer propio).
- **Cómo verificar:** la tarjeta queda a 16 DIP del borde inferior derecho del área de trabajo en ambos monitores.

### QP-031 — Cerrar un panel con una descarga en curso puede perderla o dejar restos en %TEMP%
- **Estado:** Por verificar · **Severidad:** Media · **Área:** [downloads] · **Origen:** revisión tarea 3.2
- **Dónde:** `Services/Downloads/DownloadBridge.cs` → `OnDownloadStarting` (handler de `StateChanged`); `AppWindow/AppHostWindow.xaml.cs` → `OnClosing` (`Web.Dispose()`); `Core/OverlayManager.cs` → `EnforceLiveLimit` (desalojo en Modo Lite).
- **Síntoma posible:** cerrar el panel con X, o que Lite lo desaloje, a mitad de descarga: o WebView2 la cancela y queda la carpeta `%TEMP%\QuickPanel\dl\{guid}` hasta que `CleanupStale` la borra al día, o el archivo se completa y nadie lo rebota ni lo mueve.
- **Causa (hipótesis):** tras `Web.Dispose()` no llegan más `StateChanged`. No se confirmó qué hace WebView2 con la descarga.
- **Cómo reproducir:** bajar un archivo grande y cerrar el panel con X; con `QUICKPANEL_DEBUG=1`, mirar si aparecen líneas `[DownloadBridge]` y qué queda en `%TEMP%\QuickPanel\dl`.
- **Solución propuesta:** contador de descargas activas por panel; excluir esos paneles en `EnforceLiveLimit` y diferir el `Dispose` (o avisar) mientras haya descargas. Se dejó fuera de la iteración 3 por alcance.
- **Cómo verificar:** la descarga termina en el navegador o en Descargas, sin restos.

### QP-032 — Reinicio: el navegador viejo de WebView2 podría seguir vivo al crear el entorno nuevo
- **Estado:** Por verificar · **Severidad:** Media · **Área:** [proxy] [webview] · **Origen:** revisión tarea 3.3
- **Dónde:** `App.xaml.cs` → `RestartAppAsync`; `Services/WebViewEnvironment.cs` → `WaitForBrowserExitAsync`, `GetAsync`.
- **Síntoma posible:** tras "Reiniciar ahora", el primer panel falla ("WebView2 falló") o la precarga se cierra sola.
- **Causa (hipótesis):** WebView2 exige las mismas opciones para el mismo UserDataFolder; si un `msedgewebview2` viejo sigue vivo con otros `AdditionalBrowserArguments`, la creación del control falla con `ERROR_INVALID_STATE` (0x8007139F). `RestartAppAsync` cierra los paneles y espera `BrowserProcessExited` hasta 5 s antes de lanzar la instancia nueva, pero no se confirmó que el evento llegue con el entorno precalentado y sin paneles abiertos (podría esperar siempre los 5 s por timeout).
- **Cómo reproducir:** con `QUICKPANEL_DEBUG=1`, cambiar el proxy y reiniciar, con y sin paneles abiertos; medir la espera y abrir un panel enseguida.
- **Solución propuesta:** si falla, reintentar `EnsureCoreWebView2Async` ante 0x8007139F en `AppHostWindow.InitWebViewAsync` (confirmar antes que el control WPF admite reintentar) o liberar la referencia al entorno antes de esperar.
- **Cómo verificar:** el reinicio deja paneles que abren bien al primer intento.

### QP-033 — Con varios perfiles de Chromium la descarga va al último perfil usado
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [downloads] · **Origen:** tarea 3.2
- **Dónde:** `Services/Downloads/BrowserLauncher.cs` → `ProfileDirectoryFor` (devuelve null, TODO), `Open`.
- **Síntoma:** si el navegador anfitrión tiene varios perfiles abiertos, la URL loopback se abre en el último perfil usado y la descarga aparece en la lista de ese perfil, no en el de la ventana del panel.
- **Solución propuesta:** detectar el perfil de la ventana anfitriona y pasar `--profile-directory="..."` (el punto ya está armado en `Open`).
- **Cómo verificar:** con dos perfiles, la descarga aparece en el perfil de la ventana anclada.

### QP-034 — Proxy con usuario y contraseña no soportado
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [proxy] · **Origen:** tarea 3.3
- **Dónde:** `Services/WebViewEnvironment.cs` (comentario TODO de `BasicAuthenticationRequested`); `TryNormalizeProxyServer` rechaza `@`.
- **Síntoma:** un proxy que exige credenciales hace fallar las cargas de los paneles; la UI lo advierte en la nota.
- **Solución propuesta:** manejar `CoreWebView2.BasicAuthenticationRequested` en `AppHostWindow.InitWebViewAsync` con credenciales guardadas de forma segura (no en settings.json en texto plano).

### QP-035 — Importar settings pisa los campos propios del equipo
- **Estado:** Abierto (ya pasaba antes con LiteMode, DockScale, etc.) · **Severidad:** Baja · **Área:** [settings] · **Origen:** revisión tarea 3.3
- **Dónde:** `Services/SettingsService.cs` → `Import`.
- **Síntoma:** importar un backup de otra PC reemplaza ProxyMode/ProxyServer/ProxyBypass, SendDownloadsToBrowser, LiteMode y demás campos de `SyncMerger.PreserveDeviceLocal`. No hay riesgo de inyección (`BuildArguments` revalida).
- **Solución propuesta:** si se quiere que sean del equipo también al importar, llamar `SyncMerger.PreserveDeviceLocal(Current, loaded)` antes de `Current = loaded`. Decidir si un import en la misma PC debe restaurarlos.

### QP-036 — Traducciones de las claves de la iteración 3 sin revisar
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [i18n] · **Origen:** tareas 3.1–3.3
- **Dónde:** `Services/Translations.cs`, claves `Tray_TestToasts`, `Debug_Toast*`, `Tray_TestDownload`, `Download_*`, `Settings_SendDownloads*`, `Settings_Proxy*`, `Proxy_*`, `App_RestartFailed`.
- **Síntoma:** los 7 idiomas distintos de inglés y español los tradujo un agente sin revisión.
- **Solución propuesta:** revisarlos con alguien que hable cada idioma.

### QP-046 — Google sin token guardado abre el navegador al sincronizar y retiene el gate
- **Estado:** Por verificar (ya pasaba antes) · **Severidad:** Baja · **Área:** [sync] · **Origen:** revisión de la spec 001, T1
- **Dónde:** `Services/CloudSync/GoogleDriveSyncProvider.cs` → `EnsureServiceAsync` (`GoogleWebAuthorizationBroker.AuthorizeAsync` sin token de cancelación); `CloudSyncService.SyncOnCloseAsync`.
- **Síntoma posible:** si el token store de Google está vacío o corrupto con la cuenta vinculada, cualquier sync abre el navegador para autorizar y retiene `_gate` sin límite. Desde la spec 001, el cierre espera ese gate y tarda los 10 s completos.
- **Cómo reproducir:** con Google vinculado, borrar la carpeta del token store y salir de la app.
- **Solución propuesta:** en los syncs automáticos y al cerrar, no autorizar de forma interactiva: cargar el token del store y fallar si no hay (como OneDrive con `allowInteractive: false`).
- **Cómo verificar:** sin token, salir es inmediato y no se abre el navegador.

### QP-048 — Un `Save` entre la serialización y `ClearDirty` deja el cambio sin subir hasta el próximo arranque
- **Estado:** Abierto (ya pasaba antes) · **Severidad:** Baja · **Área:** [sync] · **Origen:** revisión de la spec 001, T1
- **Dónde:** `Services/CloudSync/CloudSyncService.cs` → `UploadAsync` (`SerializeCurrent` → subida → `ClearDirty`).
- **Síntoma:** un cambio guardado en la UI durante la subida queda con `IsDirty = false` y no se sube hasta el sync del próximo arranque. No se pierde.
- **Solución propuesta:** una versión de dirty (contador) que `UploadAsync` captura al serializar y que `ClearDirty` solo limpia si no cambió.

### QP-050 — `StartAutoSync` del sync de arranque puede rearmar timers después del cierre
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [sync] · **Origen:** revisión de la spec 001
- **Dónde:** `App.xaml.cs` → `OnStartup` (`Task.Run { await SyncAsync(); StartAutoSync(); }`), `OnExit`; `CloudSyncService.StartAutoSync` / `StopAutoSync`.
- **Síntoma:** si el sync de arranque dura más que los 10 s de espera al cerrar, o en la rama `_restarting` (que no espera), `StartAutoSync` puede rearmar los timers y la suscripción a `Changed` después del último `StopAutoSync`. En la práctica no tiene efecto, porque el proceso termina enseguida.
- **Causa:** `StartAutoSync` corre en el pool y toca campos estáticos sin sincronizar, en paralelo con `StopAutoSync`, que corre en el hilo de UI.
- **Solución propuesta:** un flag `_shuttingDown` en `CloudSyncService` que `StopAutoSync` del cierre ponga y que `StartAutoSync` respete.

### QP-052 — `OnProcessFailed` resetea el entorno quizás antes de liberar el UserDataFolder
- **Estado:** Por verificar (ya pasaba antes) · **Severidad:** Baja · **Área:** [webview] · **Origen:** revisión de la spec 002
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `OnProcessFailed`; `Services/WebViewEnvironment.cs` → `GetAsync`.
- **Síntoma posible:** si un panel se reabre justo después de una caída del navegador y los argumentos cambiaron (proxy pendiente), `CreateAsync` podría fallar con 0x8007139F porque el navegador viejo todavía no liberó el UserDataFolder.
- **Cómo reproducir:** con un proxy pendiente de reinicio, matar el `msedgewebview2.exe` principal con un panel abierto y reabrir enseguida, con `QUICKPANEL_DEBUG=1`.
- **Solución propuesta:** resetear solo desde `BrowserProcessExited` (que llega cuando el proceso ya salió) y que `OnProcessFailed` deje de llamar `ResetAsync` en el caso del navegador.

### QP-053 — Logins abiertos en ventana nueva quedan en el panel: sin prueba en ejecución
- **Estado:** Por verificar · **Severidad:** Media · **Área:** [webview] · **Origen:** cambio suelto (logins en el panel)
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `OnNewWindowRequested`, `IsAuthUrl`; `AppWindow/AuthPopupWindow.cs`.
- **Síntoma previo:** `NewWindowRequested` mandaba todo al navegador sin mirar la URL; "Acceder" de la página de Calendar (`<a target="_blank">` a `accounts.google.com`), "Agregar otra cuenta" de Gmail y los popups OAuth se logueaban en el navegador y no en el panel.
- **Riesgos a mirar:** la ventana emergente comparte perfil con el panel (`NewWindow` debe venir del mismo perfil o WebView2 lanza); un `window.open` con tamaño de la propia app (ej. "abrir en ventana nueva" de Gmail) ahora abre en la ventana emergente y no en el navegador.
- **Cómo verificar:**
  - [ ] Calendar deslogueado → "Acceder": el login de Google se hace en el panel y termina en Calendar.
  - [ ] Gmail → avatar → "Agregar otra cuenta": el login queda en el panel y abre `/u/1`.
  - [ ] Una app con "Continuar con Google" en popup (ej. Notion): se abre una ventana de QuickPanel, al terminar se cierra sola y la app queda logueada; el panel no se oculta mientras la ventana tiene el foco.
  - [ ] Un link externo normal (`target=_blank` a otro dominio) sigue yendo al navegador.

### QP-057 — Íconos correctos (spec 004): sin prueba en ejecución
- **Estado:** Por verificar · **Severidad:** Media · **Área:** [icons] · **Origen:** spec 004
- **Dónde:** `Services/IconCache.cs` (`DownloadWithFallback`, `Adopt`, `AdoptCore`, `OfferPageIcon`); `AppWindow/AppHostWindow.xaml.cs` (`FaviconChanged`, `LoadIcon`); `Settings/AddAppDialog.xaml.cs`; `Settings/ManageAppsWindow.xaml.cs`.
- **Cómo verificar:** checklist de `docs/specs/004-iconos-correctos/tasks.md`. Con `QUICKPANEL_DEBUG=1`, `debug.log` registra la URL ofrecida por la página, el resultado del sondeo y si se adoptó.

### QP-060 — `AppHostWindow.LoadIcon` lee el ícono custom en el hilo de UI
- **Estado:** Abierto · **Severidad:** Baja · **Área:** [icons] · **Origen:** revisión de la spec 004
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `LoadIcon` (usa `IconCache.Get`, que lee rutas locales de forma sincrónica).
- **Síntoma posible:** con un ícono custom en una ruta de red lenta y sin caché, abrir el panel bloquea la UI un momento. Mismo problema que QP-006 en el dock. Además, si el archivo custom existe pero no es una imagen válida, ya no se muestra el favicon remoto como respaldo.
- **Solución propuesta:** la misma que QP-006 (lectura local en segundo plano con `IconUpdated`).

### QP-054 — Popup de login abierto con `window.open` sin tamaño se navega en el panel y pierde `window.opener`
- **Estado:** Abierto · **Severidad:** Media · **Área:** [webview] · **Origen:** spec 003 (riesgo conocido; Ferdium #2538)
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `OnNewWindowRequested` (usa `WindowFeatures.HasSize` para decidir popup).
- **Síntoma posible:** un "Continuar con Google/Microsoft" que abre el login con `window.open(url)` sin tamaño se navega en el panel: la página de la app se reemplaza y, al terminar, el login no puede devolver el resultado por `window.opener`; la app queda sin loguear.
- **Cómo reproducir:** una app cuyo botón de login use `window.open` sin features; pulsar el botón.
- **Solución propuesta:** si la URL es de login (`LinkClassifier.IsAuthUrl`) y no es claramente un link (`ev.IsUserInitiated` con `Name` vacío no alcanza a distinguirlo), abrirla en `AuthPopupWindow` en vez de navegar en el panel. Contra: "Acceder" de Calendar (link con `noopener`) quedaría en el popup en lugar del panel. Decidir con un caso real.
- **Cómo verificar:** el login en popup sin tamaño termina y la app queda logueada.

---

## Aceptados (conocidos, sin arreglo previsto)

- **QP-058 [icons] El ícono adoptado de la página queda fijo en disco y no se revierte.** `IconCache.AdoptCore` lo guarda bajo la key de la app; `OfferPageIcon` lo actualiza como mucho una vez por sesión y no lo revierte si el sitio empieza a servir `favicon.ico` propio. En Calendar muestra la fecha del primer panel de la sesión. Se acepta (D-019); si molesta, borrar `%AppData%\QuickPanel\IconCache`.
- **QP-059 [icons] Apps que redirigen a otro host nunca adoptan el ícono de la página.** El filtro de `FaviconChanged` exige el host exacto de la app (para no tomar íconos de logins o páginas de marketing); `chat.openai.com` redirige a `chatgpt.com`. Dependen de DuckDuckGo / s2, que hoy dan bien. Se acepta; el usuario puede corregir la URL de la app.
- **QP-055 [webview] Con la URL de la app inválida, todo link `_blank` http(s) se abre en el panel.** `LinkClassifier.IsInternal` devuelve true si `_app.Url` no parsea como absoluta ("ante la duda, no sacar del panel", como hacía `IsSameApp` en navegaciones). Solo pasa con un `settings.json` editado a mano: los diálogos siempre anteponen `https://`. Se acepta.
- **QP-056 [webview] Dominio base heurístico.** `LinkClassifier.RegistrableDomain` usa 2 etiquetas, o 3 bajo un ccTLD con segundo nivel conocido (`com.uy`, `co.uk`…), sin la lista de sufijos públicos. `user.github.io` agrupa todo `github.io` (ya pasaba) y sufijos no listados se agrupan de más. Se acepta: no se agregan paquetes; si molesta un caso concreto, se suma al set.

Registrados para que nadie los "descubra" de nuevo. Reabrir solo con un motivo nuevo.

- **QP-051 [webview] [proxy] Tras una caída del navegador, el entorno nuevo aplica el proxy pendiente sin reiniciar.** `GetAsync` recrea el entorno con `BuildArguments()` actual, ya sea vía `OnProcessFailed` o, desde la spec 002, vía `BrowserProcessExited` sin paneles. El aviso de "requiere reinicio" de una Configuración abierta queda desactualizado (`SettingsWindow.UpdateProxyRestartNote` solo se recalcula al editar). Se acepta: aplicar el ajuste es lo que el usuario quería, y el UserDataFolder ya está liberado.
- **QP-008 [icons] EditAppDialog no se actualiza cuando llega el ícono.** Si no estaba en
  caché, muestra el respaldo hasta reabrirlo. Caso raro: el dock casi siempre ya lo cacheó.
  Si hiciera falta: suscribirse a `IconCache.IconUpdated` como `AppHostWindow.OnIconUpdated`
  y desuscribirse al cerrar (el evento es estático).
- **QP-009 [icons] Un ícono que falló no se reintenta durante 5 minutos** (`_failedUntil`).
  Intencional: evita reintentar en cada rebuild sin red.
- **QP-010 [icons] Íconos que llegan con el mouse apretado esperan a soltar.**
  `RequestRebuild` se pospone mientras `IconDragReorder.IsBusy`; redibujar cortaría el clic
  o el arrastre.
- **QP-013 [cursor] ReleaseCapture no alcanza capturas de otro hilo/proceso.** `GetCapture`
  solo ve el hilo que llama; una captura del proceso de WebView2 no se suelta. Límite de la API.
- **QP-016 [settings] `LowMemoryWhenHidden` no afecta a paneles ya ocultos.** Se aplica al
  próximo ocultado (comentado en `SettingsWindow.LowMem_Click`).
- **QP-017 [cursor] Empujón del cursor en bordes.** Si `x+1` se recorta se usa `x-1`; en
  multi-monitor el cursor puede pasar un instante al otro monitor, pero vuelve a su lugar.
- **QP-023 [webview] Una precarga no abierta muestra su badge de no leídos.** El panel precargado se suscribe a `UnreadChanged` como cualquier otro (`OverlayManager.CreatePanel`), así que pasar el mouse por WhatsApp puede mostrar su contador sin haberlo abierto. Se acepta: el dato es real y, si no se abre, el badge se va con el cierre a los 90 s. Si molesta: ignorar `UnreadChanged` mientras `!_everShown` y publicar el conteo en `TakeOverFromPreload`.
- **QP-024 [webview] Precarga interrumpida antes de mostrarse y con carga colgada.** `AppHostWindow.MarkRequested` (llamado en `OverlayManager.OpenApp`) para el timer de 90 s para no cerrar un panel recién pedido. Si esa apertura se interrumpe antes de `ShowCloaked` (otra app abierta en el mismo frame) y además la primera navegación nunca llega, el panel queda encubierto y bloquea otras precargas hasta que se abra esa app. Se acepta: dos condiciones improbables a la vez, y el arreglo propuesto (que el timer cierre si `_preloading`) reabre la carrera que `MarkRequested` resolvió.
- **QP-027 [preview] Preview desalineada si el panel se mueve durante la espera.** La preview queda fija en el rect calculado al empezar `RevealAsync` hasta 1,5 s; si el navegador se mueve en ese lapso, tapa una zona corrida. Ya pasaba (antes ~100 ms).
- **QP-028 [preview] Sondeo de 50 ms deja `Task.Delay` sin cancelar.** En `OverlayManager.RevealAsync` cada vuelta crea un `Task.Delay(50)` que vence solo aunque `FirstContent` complete antes (≤ ~30 por apertura). Sin impacto práctico.
- **QP-037 [downloads] Al salir, un movimiento a Descargas de más de 3 s puede cortarse.** `LoopbackFileServer.Shutdown` espera como máximo 3 s los guardados pendientes (`onUnserved`, `SaveToDownloads` vía `Track`). Un movimiento entre volúmenes de un archivo grande puede no terminar; la fuente queda en `%TEMP%\QuickPanel\dl` y `CleanupStale` la borra al día siguiente. Se acepta: requiere salir justo durante ese movimiento, y esperar más bloquearía el cierre. Si molesta: subir el tope o avisar al usuario antes de salir.
- **QP-038 [downloads] "Guardar como" cancelado en el navegador: el archivo cae igual en Descargas.** Si el navegador pide la URL y el usuario cancela su diálogo, el GET se corta, la entrada vuelve a estar disponible y a los 120 s (TTL) `onUnserved` la mueve a Descargas con un aviso. Se acepta: es preferible a perder la descarga, y un corte de red se ve igual que una cancelación.
- **QP-039 [downloads] El servidor da por enviado el archivo apenas lo entrega al kernel.** En `LoopbackFileServer.ServeGetAsync` el envío cuenta como completo tras el último `WriteAsync`; si el navegador cancela en ese instante, el archivo se borra igual. Ventana mínima. Si hiciera falta: tras `Shutdown(Send)`, leer hasta 0 con timeout corto antes de `FinishServing`.
- **QP-040 [downloads] Respuestas de error sin leer el cuerpo pueden terminar en RST.** El parser no lee el cuerpo de la petición; un cliente que mande cuerpo puede recibir un reset en vez del 4xx. Solo afecta a peticiones inválidas (el navegador manda GET sin cuerpo).
- **QP-041 [toast] El borde-timer no reajusta su duración si la tarjeta cambia de tamaño.** `ToastWindow` arranca la animación en el primer `SizeChanged`; cambios posteriores solo recalculan `StrokeDashArray`, no el `To`. Hoy el contenido no cambia después de mostrarse. Si hiciera falta: guardar el progreso, re-`Begin` con el `To` nuevo y `Seek`.
- **QP-042 [toast] El deslizamiento de entrada asoma ~8 DIP fuera del área de trabajo.** La ventana tiene 24 DIP extra a la derecha para el slide de 24 DIP de la especificación; durante 200 ms la tarjeta puede asomar sobre una barra de tareas vertical o el monitor vecino. Cosmético. Si molesta: reducir el slide a 16 DIP en `PlayIn`.
- **QP-043 [toast] La sombra semitransparente es clickeable y cierra el toast.** Los anillos de sombra tienen alfa > 0 y reciben clics; la franja totalmente transparente no. Cosmético.
- **QP-044 [proxy] Un host DNS con etiqueta "0x…" se rechaza.** `WebViewEnvironment.TryNormalizeProxyServer` rechaza cualquier etiqueta que empiece con `0x` para que Chromium no la interprete como IPv4 hexadecimal; nombres legítimos como `0xfoo.com` quedan afuera. Usar la IP o un alias.
- **QP-045 [proxy] Si el reinicio vuelve sin salir, "Reiniciar ahora" queda deshabilitado.** `SettingsWindow` marca `_restartClicked` al hacer clic; si `RestartAppAsync` retorna sin reiniciar (ya había uno en curso) o lanza, el botón queda deshabilitado hasta reabrir Configuración. Caso raro: cualquier fallo de `Process.Start` termina igual en `ExitApp`.

---

## Resueltos

### QP-011 — Captura algo borrosa con escalado > 100 %
- **Estado:** Resuelto (sin probar; antes Aceptado) · **Área:** [preview]
- **Contexto:** Se decodifica a `DecodePixelWidth` = ancho en DIPs para ahorrar memoria. Solo se ve durante la animación. Si molesta: multiplicar por `VisualTreeHelper.GetDpi(this).DpiScaleX`.
- **Arreglo:** `AppHostWindow.CapturePreviewAsync` decodifica la captura en píxeles físicos (`DpiScaleX`).
- **Resuelto en:** `5e697b0` (spec 002)

### QP-020 — Entorno de WebView2 precalentado sin paneles: si muere su navegador no se descarta
- **Estado:** Resuelto (sin probar) · **Severidad:** Baja · **Área:** [webview] · **Origen:** revisión tarea 2.1
- **Dónde:** `Services/WebViewEnvironment.cs` → `GetAsync`; `App.xaml.cs` → `OnStartup` (precalentamiento); `AppWindow/AppHostWindow.xaml.cs` → `OnProcessFailed` (único que llama `ResetAsync`).
- **Síntoma posible:** si el proceso de navegador del entorno muere sin ningún panel abierto, el primer panel recibe el entorno muerto y `EnsureCoreWebView2Async` falla.
- **Causa:** `ResetAsync` solo lo dispara un panel vivo desde `OnProcessFailed`. El precalentamiento hace más probable el caso, porque el entorno vive desde el arranque sin paneles.
- **Cómo reproducir:** con la app ociosa y sin paneles, matar el `msedgewebview2.exe` principal y abrir un panel.
- **Solución propuesta:** en `GetAsync`, al crear el entorno, suscribir `env.BrowserProcessExited` y llamar a `ResetAsync(env)` (asíncrono y condicional, ver decisión 7 de la iteración 1). Revisar que no choque con el uso de `BrowserProcessExited` que agregó la iteración 3 en el mismo archivo.
- **Cómo verificar:** tras matar el proceso, el panel siguiente abre bien.
- **Arreglo:** `WebViewEnvironment.GetAsync` suscribe `BrowserProcessExited` y llama `ResetAsync` si `BrowserProcessExitKind == Failed` (una salida normal no descarta el precalentado).
- **Resuelto en:** `5e697b0` (spec 002)

### QP-025 — "Precargar paneles" habilitado con Lite; precalentamiento solo al arrancar
- **Estado:** Resuelto (sin probar; antes Aceptado) · **Área:** [settings]
- **Contexto:** Con Lite encendido el switch sigue activo aunque no tiene efecto (`OverlayManager.PreloadApp` y `App.OnStartup` lo excluyen). El precalentamiento del entorno se decide en `App.OnStartup`; cambiar el switch o Lite recién lo afecta al reiniciar. La precarga por hover sí aplica en caliente.
- **Arreglo:** `SettingsWindow.UpdatePreloadEnabled` deshabilita "Precargar paneles" con Lite encendido (al cargar y en `Lite_Click`).
- **Resuelto en:** `5e697b0` (spec 002)

### QP-026 — Re-clic en el mismo ícono durante la espera corta la preview sin fundido
- **Estado:** Resuelto (sin probar; antes Aceptado) · **Área:** [preview]
- **Contexto:** `OverlayManager.OpenApp` hace `_proxy.HideNow()` en cada apertura; si el panel ya está a la vista, la preview desaparece de golpe. Cosmético. Si molesta: en ese camino, `FadeOut()` cuando el proxy es de la misma app.
- **Arreglo:** `OverlayManager.OpenApp` funde la preview (`FadeOut`) si es de la misma app y su panel ya está a la vista (`_proxyAppId`).
- **Resuelto en:** `5e697b0` (spec 002)

### QP-047 — `settings.json` se escribe sin temporal: cortar el proceso a mitad lo trunca
- **Estado:** Resuelto (sin probar) · **Severidad:** Baja · **Área:** [settings] · **Origen:** revisión de la spec 001, T1
- **Dónde:** `Services/SettingsService.cs` → `Replace`, `Save` (`File.WriteAllText` directo).
- **Síntoma posible:** si el proceso termina justo durante la escritura (por ejemplo, al vencer los 10 s del sync al cerrar mientras `Replace` escribe), `settings.json` queda truncado y `Load` arranca con la configuración por defecto.
- **Solución propuesta:** escribir a un temporal y `File.Move(tmp, FilePath, overwrite: true)`, como `HistoryStore.WriteSnapshot` e `IconCache.WriteToDisk`.
- **Cómo verificar:** revisión de código; la ventana es de milisegundos.
- **Arreglo:** `SettingsService.WriteFileAtomic` (temporal único + `File.Move` con overwrite, bajo lock) en `Save`, `Replace` y `MarkSyncSuccess`; `Load` borra temporales huérfanos de más de 1 min.
- **Resuelto en:** `5e697b0` (spec 002)

### QP-005 — En modo Realtime, el último cambio antes de cerrar no se sube
- **Estado:** Resuelto (sin probar) · **Severidad:** Media · **Área:** [sync] · **Origen:** revisión tarea 1.2
- **Dónde:** `App.xaml.cs` → `OnExit`: `FlushPending()` → `SyncOnCloseAsync()` → `StopAutoSync()`.
- **Síntoma:** con sincronización en tiempo real, un cambio hecho justo antes de salir queda
  solo en local hasta el próximo arranque.
- **Causa:** `FlushPending` dispara `Changed`, que arma el debounce de CloudSync, y
  `StopAutoSync` lo cancela. `SyncOnCloseAsync` solo sube con el intervalo "al cerrar".
- **Solución propuesta:** en `OnExit`, si `IsDirty` y el modo es Realtime, subir de forma
  sincrónica con el mismo timeout de 10 s que usa `SyncOnCloseAsync`.
- **Cómo verificar:** cambiar el tema, salir enseguida y comprobar en otra PC.
- **Arreglo:** `CloudSyncService.SyncOnCloseAsync` cubre Realtime y retiene el gate durante la subida (`SyncCoreAsync`); `App.OnExit` corre el sync en el pool con tope de 10 s y llama `StopAutoSync` antes y después.
- **Resuelto en:** `c2a0792` (spec 001)

### QP-007 — Ícono custom roto se relee en cada rebuild
- **Estado:** Resuelto (sin probar) · **Severidad:** Baja · **Área:** [icons] · **Origen:** revisión tarea 1.1
- **Dónde:** `Services/IconCache.cs` → `Get` (rama local).
- **Síntoma:** una ruta custom con un archivo inválido se lee y decodifica en cada `RebuildApps`.
- **Solución propuesta:** aplicar `_failedUntil` también a claves locales, o invalidar por
  fecha de modificación del archivo.
- **Arreglo:** `IconCache.Get` aplica `_failedUntil` (5 min) también a rutas locales.
- **Resuelto en:** `c2a0792` (spec 001)

### QP-014 — history.json corrupto descarta el historial sin migrar
- **Estado:** Resuelto (sin probar) · **Severidad:** Baja · **Área:** [history] · **Origen:** revisión tarea 1.2
- **Dónde:** `Services/HistoryStore.cs` → `Load`.
- **Síntoma:** si `history.json` existe pero no se puede leer, se arranca vacío y la
  migración desde `settings.json` no corre (el archivo existe).
- **Solución propuesta:** renombrar el archivo corrupto a `history.json.bad` antes de la
  primera escritura, para poder recuperarlo a mano.
- **Arreglo:** `HistoryStore.Load`: ante `JsonException` mueve a `history.json.bad` y corre `Migrate()`.
- **Resuelto en:** `c2a0792` (spec 001)

### QP-015 — `OpenStartTs` viejo infla el tiempo de `first-navigation-completed`
- **Estado:** Resuelto (sin probar) · **Severidad:** Baja · **Área:** [diag] · **Origen:** tarea 1.7
- **Dónde:** `AppWindow/AppHostWindow.xaml.cs` → `OpenStartTs`, handler de
  `NavigationCompleted`; `Core/OverlayManager.cs` → `OpenApp`.
- **Síntoma:** al reabrir un panel existente no hay `NavigationCompleted`, la marca queda
  puesta y la próxima navegación interna registra un tiempo enorme. Solo afecta el log.
- **Solución propuesta:** poner `OpenStartTs = 0` en `Reveal`/`ShowAndFocus` cuando el panel
  ya completó su primera carga (`_firstContent.Task.IsCompleted`).
- **Arreglo:** `AppHostWindow.Reveal` y `ShowAndFocus` ponen `OpenStartTs = 0` si la primera carga ya terminó.
- **Resuelto en:** `c2a0792` (spec 001)

### QP-022 — Minimizar sin pasar por `HidePanel` (Win+D) deja la preview hasta 1,5 s
- **Estado:** Resuelto (sin probar) · **Severidad:** Baja · **Área:** [preview] · **Origen:** revisión tarea 2.3
- **Dónde:** `Core/OverlayManager.cs` → `RevealAsync` (bucle de espera de `FirstContent`, condición `win.IsClosed || !win.IsShownToUser`).
- **Síntoma posible:** si durante la apertura el panel se minimiza por fuera de `HidePanel` (Win+D, minimizar el navegador dueño), `IsVisible` puede seguir en true y la preview topmost queda encima hasta el tope de 1,5 s.
- **Solución propuesta:** agregar `win.WindowState == WindowState.Minimized` (o un chequeo de que el ancla no esté minimizada) a la condición de corte.
- **Cómo verificar:** abrir un panel y apretar Win+D enseguida: la preview no queda flotando.
- **Arreglo:** `OverlayManager.RevealAsync` corta la espera de la preview también si el panel o el ancla están minimizados (`Gone()`).
- **Resuelto en:** `c2a0792` (spec 001)

### QP-049 — El hook `restrict-to-docs.ps1` bloquea al implementador y rutas válidas de `docs/`
- **Estado:** Resuelto (sin probar) · **Severidad:** Media · **Área:** [tooling] · **Origen:** spec 001
- **Dónde:** `.claude/agents/orquestador.md` (hook en el frontmatter), `.claude/settings.json` (`"agent": "orquestador"`), `.claude/hooks/restrict-to-docs.ps1`.
- **Síntoma:** (1) los `Edit`/`Write` del implementador fuera de `docs/` se bloquean con "el orquestador solo puede escribir dentro de docs/" (en T1 no se bloquearon: hipótesis, timeout de 10 s de PowerShell en frío, que no bloquea). (2) Los `Write` del orquestador a `docs/specs/...` también se bloquean.
- **Causa:** (1) el hook del agente principal se aplica a toda la sesión, incluidos los subagentes. (2) Hipótesis: PowerShell 5 lee stdin sin UTF-8 y la "ó" de "Programación" llega rota, así que la comparación con `CLAUDE_PROJECT_DIR` falla.
- **Solución propuesta:** en el script, `[Console]::InputEncoding = [System.Text.Encoding]::UTF8` (y `OutputEncoding`); salir con 0 si `$data.agent_type` existe y no es `orquestador` (confirmar que Claude Code manda ese campo); subir el `timeout` a 30.
- **Cómo verificar:** el implementador edita código; el orquestador escribe en `docs/specs/` con `Write`; el orquestador sigue bloqueado fuera de `docs/`.
- **Arreglo:** Lucas corrigió `restrict-to-docs.ps1` (stdin en UTF-8 y paso libre si `agent_type` no es `orquestador`); el implementador y el orquestador escriben bien desde la T1 de la spec 001. El `timeout` del frontmatter sigue en 10 s: si PowerShell tarda más, el hook no bloquea (subirlo a 30 es opcional).
- **Resuelto en:** `c2a0792` (hook de `.claude/`)
