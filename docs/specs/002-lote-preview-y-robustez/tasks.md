# 002 — Tareas

| # | Tarea | Revisión | Estado | Resultado |
|---|---|---|---|---|
| T1 | QP-011, QP-025, QP-026, QP-047, QP-020 (un encargo) | Sí (foco en QP-020 y QP-047) | Hecha | Build OK, 0 warnings; revisor: APROBADO CON MENORES → 2 corregidos (lock y limpieza de .tmp) |

## Notas por tarea
### T1
- Encargo: ver plan.md.
- Revisor, menores corregidos: `WriteFileAtomic` bajo `_writeLock` (Save en UI y Replace en pool); `CleanupStaleTemps` en `Load` (temporales de más de 1 min).
- IDs de ISSUES generados: QP-051 (Aceptado), QP-052.

## Prueba manual
- [ ] Con escalado al 150 %: abrir un panel ya usado; la preview de la animación se ve nítida.
- [ ] Configuración: con Lite encendido, "Precargar paneles" aparece deshabilitado; al apagar Lite se habilita en el momento.
- [ ] Abrir un panel con animación y volver a hacer clic en su ícono enseguida: la preview se funde, no desaparece de golpe.
- [ ] Cambiar ajustes varias veces: `settings.json` es válido y no quedan `.tmp` en `%AppData%\QuickPanel`.
- [ ] Sin paneles abiertos, matar el `msedgewebview2.exe` principal y abrir un panel: abre bien.
- [ ] Cerrar todos los paneles y abrir otro: abre normal y rápido (no se recrea el entorno).
- [ ] Cambiar el proxy y "Reiniciar ahora": reinicia bien.
