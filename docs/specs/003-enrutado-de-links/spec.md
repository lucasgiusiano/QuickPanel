# 003 — Enrutado de links unificado

**Estado:** Implementado (sin probar)
**Pedido por:** Lucas · **Fecha:** 2026-12-05

## Problema
Al cambiar de cuenta en Gmail (volver a la cuenta principal), el panel manda la otra cuenta
al navegador. La navegación en la misma ventana y las ventanas nuevas (`target=_blank`,
`window.open`) usan reglas distintas: las primeras quedan en el panel si son del mismo
dominio base; las segundas solo si son un login o un popup con tamaño. Además, el dominio
base se calcula con las dos últimas etiquetas del host, que falla con dominios de país
(`.com.uy`, `.co.uk`).

## Objetivo
Que la app decida de forma consistente qué queda en el panel y qué va al navegador, sin
reglas específicas por sitio (modelo de Nativefier: mismo dominio base o página de login →
interno).

## Requisitos
- R1 — Un único clasificador de URLs "interna / externa" usado por `NavigationStarting` y
  `NewWindowRequested`. Interna = mismo dominio registrable que la URL de la app, o página
  de login conocida.
- R2 — El dominio registrable contempla dominios de segundo nivel de país
  (`com.uy`, `co.uk`, `com.ar`…). IPs y hosts sin punto se comparan enteros.
- R3 — Ventana nueva interna: si es un popup con tamaño, sigue en `AuthPopupWindow`; si
  no, se navega en el panel.
- R4 — Ventana nueva externa → navegador, como hoy. Ventana en blanco sin tamaño → se
  ignora, como hoy.
- R5 — `facebook.com` deja de ser interno por host completo: solo sus rutas de login
  (`/login`, `/dialog/oauth`, `/vNN.N/dialog/oauth`) cuentan como login, para que un link
  cualquiera a Facebook desde otra app no se abra en el panel.

## Fuera de alcance
- `IconCache.RootDomain` (íconos): se trata en el bug de íconos.
- Reglas por app configurables por el usuario (estilo Rambox/Wavebox).
- Popups de login abiertos con `window.open` sin tamaño (queda registrado como riesgo).

## Criterios de aceptación
- [ ] Cambiar de cuenta en Gmail/Calendar queda en el panel.
- [ ] Login de Calendar y "Agregar otra cuenta" de Gmail siguen quedando en el panel.
- [ ] Un link `_blank` a otro dominio va al navegador.
- [ ] `tienda.com.uy` y `banco.com.uy` no se consideran la misma app.
- [ ] `dotnet build` sin errores ni warnings nuevos.
