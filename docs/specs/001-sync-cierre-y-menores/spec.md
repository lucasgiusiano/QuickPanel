# 001 — Sync al cerrar en Realtime y correcciones menores

**Estado:** Implementado (sin probar)
**Pedido por:** Lucas · **Fecha:** 2026-11-29

## Problema
- QP-005: con sincronización en tiempo real, un cambio hecho justo antes de salir queda solo en local hasta el próximo arranque.
- QP-022: si el panel se minimiza durante la apertura sin pasar por `HidePanel`, la preview puede quedar flotando hasta 1,5 s.
- QP-015: al reabrir un panel ya cargado, `OpenStartTs` queda puesto e infla el tiempo de la próxima navegación en el log.
- QP-014: un `history.json` corrupto se descarta sin dejar copia y sin intentar la migración.
- QP-007: un ícono custom con archivo inválido se relee y decodifica en cada rebuild del dock.

## Objetivo
Cerrar esas cinco entradas de `ISSUES.md` con cambios mínimos.

## Requisitos
- R1 — En modo Realtime, al salir de la app (no en reinicio) se suben los cambios pendientes, con el mismo tope de 10 s que el modo "al cerrar". Si hay un sync en curso, se espera a que termine en lugar de cortarlo.
- R2 — La espera de la preview en `RevealAsync` se corta si el panel o el ancla están minimizados.
- R3 — `OpenStartTs` vuelve a 0 al mostrar un panel que ya completó su primera carga.
- R4 — Si `history.json` no es JSON válido, se renombra a `history.json.bad` y se intenta la migración desde `settings.json`.
- R5 — Un ícono custom local que falla al cargar entra en la caché negativa (5 min, igual que los remotos).

## Fuera de alcance
- QP-006 (íconos en rutas de red), QP-003, QP-020 y el resto de las entradas abiertas.
- Invalidar el caché de íconos custom cuando el archivo cambia.

## Criterios de aceptación
- [ ] `dotnet build` sin warnings nuevos.
- [ ] Realtime: cambiar el tema y salir enseguida → el cambio llega a la otra PC.
- [ ] Modo "al cerrar": sigue igual.
- [ ] Reinicio por proxy: no sincroniza al salir (sigue igual).
- [ ] Las demás según la checklist de `tasks.md`.

## Preguntas abiertas
- Ninguna.
