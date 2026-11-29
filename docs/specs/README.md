# Specs — cómo se planifica e implementa un cambio

Cada funcionalidad o corrección no trivial tiene su carpeta `docs/specs/NNN-slug/` con tres
archivos. Es el mismo ciclo que Spec Kit (especificar → planificar → tareas → implementar)
pero en Markdown plano y llevado por el orquestador.

| Archivo | Quién lo escribe | Contenido |
|---|---|---|
| `spec.md` | Orquestador, a partir del pedido de Lucas | Qué y por qué. Sin detalles de código. |
| `plan.md` | Orquestador, después de diagnosticar con graphify y el código | Cómo y dónde: diseño, archivos, riesgos. |
| `tasks.md` | Orquestador, y lo actualiza en cada paso | Tareas en orden, estado, resultado de revisión. |

**Numeración:** `NNN` es el siguiente número libre (001, 002…); `slug` son 2–4 palabras en
kebab-case. Ejemplo: `docs/specs/001-notificaciones-nativas/`.

**Cuándo NO hace falta spec:** un cambio de un solo archivo, sin decisiones de diseño ni
riesgo (un texto, una constante, un bug obvio). Basta una línea en `HISTORY.md` al
cerrarlo.

## Ciclo

1. **Especificar.** El orquestador escribe `spec.md` con lo que pidió Lucas. Si algo
   ambiguo cambia lo que se construye, hace UNA pregunta antes de seguir.
2. **Planificar.** Lee `CONTEXT.md`, las decisiones relacionadas y las entradas de
   `ISSUES.md` del área; navega el código con graphify; escribe `plan.md`. Las decisiones
   nuevas van a `DECISIONS.md` (`Pendiente` hasta que Lucas las confirme si son de
   producto).
3. **Tareas.** Escribe `tasks.md`: tareas chicas que compilen por separado, cada una con
   su encargo resumido y si requiere revisión.
4. **Implementar.** Por cada tarea: encargo al implementador → control rápido → revisor
   cuando corresponde → correcciones. `tasks.md` se actualiza al cerrar cada tarea.
5. **Cerrar.** Entrada nueva en `HISTORY.md`; problemas no resueltos en `ISSUES.md`;
   decisiones en `DECISIONS.md`; `CONTEXT.md` si cambió la arquitectura o apareció una
   regla nueva; `graphify update .`; checklist de prueba manual para Lucas.

## Plantillas

### `spec.md`

```markdown
# NNN — Título

**Estado:** Borrador · En curso · Implementado (sin probar) · Cerrado
**Pedido por:** Lucas · **Fecha:** AAAA-MM-DD

## Problema
Qué le pasa al usuario hoy o qué no puede hacer.

## Objetivo
Qué tiene que poder hacer cuando esto esté listo.

## Requisitos
- R1 — …
- R2 — …

## Fuera de alcance
- …

## Criterios de aceptación
- [ ] …

## Preguntas abiertas
- …
```

### `plan.md`

```markdown
# NNN — Plan

## Diagnóstico
Cómo funciona hoy la parte afectada (con referencias `Archivo.cs` + método) y qué
encontró graphify. Hechos verificados en el código, no supuestos.

## Diseño
Qué se cambia y por qué este enfoque. Alternativas descartadas en una línea cada una.

## Archivos
| Archivo | Cambio |
|---|---|

## Settings y textos
Campos nuevos (y si son propios del equipo), claves nuevas de Translations.

## Riesgos y zonas de revisión
- …

## Decisiones
D-NNN nuevas o afectadas.
```

### `tasks.md`

```markdown
# NNN — Tareas

| # | Tarea | Revisión | Estado | Resultado |
|---|---|---|---|---|
| T1 | … | Sí / No | Pendiente · En curso · Hecha · Bloqueada | Build OK, revisor: APROBADO… |

## Notas por tarea
### T1
- Encargo: resumen de lo que se le pidió al implementador.
- Desvíos y hallazgos: lo que reportaron implementador y revisor.
- IDs de ISSUES generados: QP-NNN.

## Prueba manual
- [ ] …
```
