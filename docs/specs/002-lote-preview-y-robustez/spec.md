# 002 — Preview nítida, switch de precarga y robustez

**Estado:** Implementado (sin probar)
**Pedido por:** Lucas · **Fecha:** 2026-11-29

## Problema
- QP-011: con escalado > 100 % la preview de apertura se ve borrosa.
- QP-025: "Precargar paneles" se ve activo con Modo Lite encendido, aunque no hace nada.
- QP-026: re-clic en el ícono de un panel ya visible durante la espera corta la preview sin fundido.
- QP-047: `settings.json` se escribe directo; un corte a mitad lo trunca y se pierde la configuración.
- QP-020: si el navegador de WebView2 muere sin paneles abiertos, el primer panel recibe un entorno muerto.

## Requisitos
- R1 — La preview se decodifica al ancho en píxeles físicos del monitor del panel.
- R2 — El switch "Precargar paneles" queda deshabilitado mientras Lite está encendido (al abrir Configuración y al cambiar Lite).
- R3 — Si la preview en pantalla es de la misma app y su panel ya está a la vista, una apertura nueva la funde en vez de cortarla.
- R4 — `settings.json` (y `last-sync`) se escriben a un temporal único y se reemplazan con `File.Move(..., overwrite: true)`.
- R5 — Si el proceso de navegador del entorno compartido termina con falla (`BrowserProcessExitKind.Failed`), el entorno se descarta aunque no haya paneles.

## Fuera de alcance
- La exportación de settings (ruta elegida por el usuario).
- Resetear el entorno ante una salida normal del navegador.

## Criterios de aceptación
- [ ] `dotnet build` sin warnings nuevos.
- [ ] Checklist de `tasks.md`.
