# 001 — Tareas

| # | Tarea | Revisión | Estado | Resultado |
|---|---|---|---|---|
| T1 | QP-005: sync al cerrar en Realtime (`CloudSyncService`, `App.OnExit`) | Sí | Hecha | Build OK, 0 warnings; revisor: APROBADO CON MENORES → corregidos → APROBADO |
| T2 | QP-022, QP-015, QP-014, QP-007 (cuatro archivos, cambios chicos) | Sí | Hecha | Build OK, 0 warnings; revisor: APROBADO |

## Notas por tarea
### T1
- Encargo: ver plan.md, QP-005.
- Desvíos y hallazgos: ninguno. Punto delicado reportado: entre soltar `_gate` y `SyncAsync` otro sync podría tomarlo (improbable, `StopAutoSync` ya corrió).
- Revisor, menores (corregidos en un segundo encargo, verificados por el revisor):
  1. `CloudSyncService.SyncOnCloseAsync`: un callback de debounce ya en cola puede tomar el gate entre `Release` y el `WaitAsync(0)` de `SyncAsync`, y la subida al cerrar se saltea. Corrección: extraer el cuerpo de `SyncAsync` a `SyncCoreAsync(provider, ct)` sin gate; `SyncOnCloseAsync` toma el gate, llama a `SyncCoreAsync` si `IsDirty` y lo suelta en `finally`.
  2. `App.OnExit`: si se cierra durante el sync de arranque, al terminar este llama a `StartAutoSync()` después del `StopAutoSync` adelantado. Corrección: un segundo `StopAutoSync()` (idempotente) después del `if/else`.
- IDs de ISSUES generados: QP-046, QP-047, QP-048 (riesgos previos que señaló el revisor), QP-049 (hook).

### T2
- Encargo: ver plan.md, QP-022 / QP-015 / QP-014 / QP-007.
- Primer intento: sin cambios; los `Edit` los rechazó el hook del orquestador (QP-049). El implementador no lo esquivó.
- Segundo intento (hook corregido): hecho sin desvíos. Revisor: APROBADO, sin menores.
- IDs de ISSUES generados: QP-050 (rearme de timers por el sync de arranque, inocuo).

## Prueba manual
- [ ] Realtime vinculado: cambiar el tema y salir por la bandeja enseguida (< 5 s) → en la otra PC llega el cambio.
- [ ] Realtime: cambiar algo, esperar ~6 s (arranca el debounce) y salir → llega igual; la salida no tarda más de ~10 s.
- [ ] Sin red, en Realtime: salir tarda como mucho ~10 s y no cuelga.
- [ ] "Al cerrar": sigue subiendo al salir. "Solo manual" y "cada 15 min": no suben al salir.
- [ ] Cambiar el proxy y "Reiniciar ahora": reinicia sin demora extra.
- [ ] Abrir un panel con animación y minimizar el navegador enseguida: la preview no queda flotando.
- [ ] Con `QUICKPANEL_DEBUG=1`: reabrir un panel ya cargado y navegar dentro: no aparece `first-navigation-completed` con un tiempo enorme.
- [ ] Escribir basura en `history.json` y arrancar: queda `history.json.bad` y la app funciona; el historial nuevo se guarda.
- [ ] App con ícono custom apuntando a un archivo inválido: el dock muestra la inicial y no hay relecturas en cada rebuild.
