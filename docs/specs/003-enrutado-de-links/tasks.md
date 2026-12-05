# 003 — Tareas

| # | Tarea | Revisión | Estado | Resultado |
|---|---|---|---|---|
| T1 | `LinkClassifier` + usarlo en `NavigationStarting` y `OnNewWindowRequested` | Sí (WebView2, enrutado) | Hecha | Build OK, 0 warnings; revisor: APROBADO CON MENORES → 3 corregidos |

## Notas por tarea
### T1
- Encargo: ver plan.md.
- Desvíos y hallazgos: sin desvíos. Menores del revisor corregidos: `/dialog/oauth` de Facebook como prefijo; rutas `/checkpoint` y `/two_step_verification` (2FA) como login; comparación por `IdnHost` (una app guardada con host Unicode se mandaba a sí misma al navegador, ya pasaba antes). Aceptado: URL de app inválida → todo `_blank` interno (QP-055).
- IDs de ISSUES generados: QP-054, QP-055, QP-056.

## Prueba manual
- [ ] Gmail con dos cuentas: cambiar a la otra cuenta y volver a la principal queda en el panel.
- [ ] Calendar deslogueado → "Acceder": login en el panel.
- [ ] Gmail → "Agregar otra cuenta": login en el panel.
- [ ] Un link a otro dominio (ej. un link externo en un mail): va al navegador.
- [ ] Una app con "Continuar con Google" en popup: ventana de QuickPanel que se cierra sola.
