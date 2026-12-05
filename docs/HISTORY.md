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

## 2026-12-05 — Íconos correctos
- **Spec:** docs/specs/004-iconos-correctos/
- **Commits:** sin commit
- **Qué cambió:**
  - "Agregar app", la barra del panel y el gestor de apps pasan por `IconCache` (antes cargaban `favicon.ico` directo): ChatGPT, Notion y Discord ya muestran ícono.
  - La cadena de fuentes solo acepta respuestas que son imagen; el dominio base usa `LinkClassifier.RegistrableDomain`.
  - Si el host de la app no tiene `favicon.ico` propio, el panel adopta el favicon que declara la página (D-019): Calendar deja de mostrar la "G". El preset de Calendar trae su ícono explícito.
- **Piezas nuevas:** `IconCache.Adopt` / `AdoptCore` / `OfferPageIcon`; `FaviconChanged` en `AppHostWindow`; `IconUpdated` en `ManageAppsWindow` y `AddAppDialog`; `IconUrl` en los presets. Sin settings ni claves nuevas.
- **Pendiente:** prueba manual (checklist en `tasks.md`); QP-057 a QP-060.

## 2026-12-05 — Enrutado de links unificado
- **Spec:** docs/specs/003-enrutado-de-links/
- **Commits:** `404658f`
- **Qué cambió:**
  - Navegaciones y ventanas nuevas usan el mismo clasificador: mismo dominio base que la app o login → panel; resto → navegador (D-018). Cambiar de cuenta en Gmail/Calendar queda en el panel.
  - El dominio base contempla dominios de país (`banco.com.uy` ≠ `tienda.com.uy`) y compara en punycode (`IdnHost`).
  - Facebook ya no es interno entero: solo sus rutas de login, OAuth y 2FA.
- **Piezas nuevas:** `Core/LinkClassifier.cs` (`RegistrableDomain`, `IsAuthUrl`, `IsInternal`); se quitaron `IsSameApp`, `RootDomain`, `IsAuthUrl` y `AuthHosts` de `AppHostWindow`. Sin settings ni claves nuevas.
- **Pendiente:** prueba manual (checklist en `tasks.md`); QP-054 a QP-056.

## 2026-12-05 — Los logins en ventana nueva quedan en el panel
- **Spec:** sin spec
- **Commits:** `c7c713b`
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

## Anteriores
- **Iteración 3 (nov 2026, `705d040`)** — Toast propio, descargas al navegador por rebote en `127.0.0.1`, proxy global con reinicio. Pendiente: QP-029 a QP-045.
- **Iteración 2 (nov 2026, `eb2f039`…`cd09eb3`)** — Precalentamiento de WebView2, precarga al pasar el mouse (`PreloadPanels`), fundido de la preview. Pendiente: QP-018 a QP-028; D-016.
- **Iteración 1 (nov 2026, `496a713`)** — IconCache sin bloquear la UI, `SaveSoon`, `history.json`, capturas de preview cada 30 s, reposo ligero (`LowMemoryWhenHidden`), `DebugLog`/`PerfLog`. Pendiente: QP-001 a QP-017.
- **1.0.17** — Modo escritorio con dock en 4 bordes y overlays por monitor; asa movible; sección Dock en Configuración; tamaño del dock (Normal / Mediano / Delgado); animación de apertura (Quick / Fancy / Off); sync por equipo (`PreserveDeviceLocal`); switches MD3; editar app; dock solo con clic; ocultar asa y ocultar en pantalla completa; reordenar arrastrando.
- **1.0.16** — Pedido de reseña tras una actualización (la versión 1.0.16.0 quedó quemada en Partner Center por un rechazo; se publicó como 1.0.17.0).
