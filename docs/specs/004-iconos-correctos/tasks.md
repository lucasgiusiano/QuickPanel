# 004 — Tareas

| # | Tarea | Revisión | Estado | Resultado |
|---|---|---|---|---|
| T1 | `IconCache`: validación, `RegistrableDomain`, `Adopt`, `OfferPageIcon` + consumidores (panel, gestor, diálogo) | Sí (hilos, caché) | Hecha | Build OK, 0 warnings; revisor ciclo 1: RECHAZADO (2 bloqueantes) → ciclo 2: APROBADO CON MENORES → menores corregidos |

## Notas por tarea
### T1
- Encargo: ver plan.md.
- Desvíos y hallazgos: sin desvíos del plan. Revisor ciclo 1, bloqueantes corregidos: (1) un timeout al sondear `favicon.ico` hacía adoptar el ícono de la página en apps con ícono propio (WhatsApp, Gmail) → ahora solo se adopta con respuesta HTTP 200 no-imagen o 4xx (salvo 408/429); red, 5xx, 408 y 429 no adoptan y se reintenta; (2) `ManageAppsWindow` quedaba sin ícono hasta reabrir → se suscribe a `IconUpdated`. Menores corregidos: `pageIconUrl == key` se ignora; sets `_pageIconResolved` / `_pageIconTried`; `AdoptCore` espera `_retrying` hasta 120 s en vez de salir; `TryGetCached` con `TryAdd`; presets con `IconUrl` sin cadena de fuentes; `sender` en `FaviconChanged`; sin descarga duplicada cuando key == iconUrl.
- IDs de ISSUES generados: QP-057, QP-058, QP-059, QP-060.

## Prueba manual
- [ ] "Agregar app": los 12 presets muestran ícono; Calendar el suyo (no la "G").
- [ ] Agregar Calendar desde el preset: el dock muestra el ícono de Calendar enseguida.
- [ ] Calendar ya existente (con la "G" en caché): abrir el panel logueado → el dock y la barra pasan al ícono de Calendar.
- [ ] Gmail, Drive, WhatsApp, X: mismo ícono que antes.
- [ ] Configuración → gestionar apps: todas con ícono.
- [ ] Reiniciar la app: los íconos corregidos se mantienen (caché en disco).
