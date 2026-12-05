# 004 — Íconos correctos

**Estado:** Implementado (sin probar)
**Pedido por:** Lucas · **Fecha:** 2026-12-05

## Problema
- En "Agregar app" no cargan los íconos de ChatGPT, Notion, Calendar y Discord.
- Calendar muestra en el dock y en el panel la "G" de Google en vez del ícono de Calendar.

## Objetivo
Que cada app muestre su ícono real en todos lados (diálogo, dock, menú, panel, gestor de
apps), con una regla universal y sin listas por sitio salvo en los presets.

## Requisitos
- R1 — Todos los consumidores de íconos pasan por `IconCache` (diálogo de agregar, barra del
  panel, gestor de apps): nada carga `favicon.ico` directo con `UriSource`.
- R2 — La cadena de fuentes de `IconCache` solo acepta respuestas que se decodifican como
  imagen; si no, prueba la siguiente fuente.
- R3 — Ícono declarado por la página: al cargar un panel, si el `favicon.ico` del host de la
  app no es una imagen válida, se adopta el favicon que declara la página (URL de WebView2,
  descargada en tamaño original) como ícono de la app. Una vez por app y por sesión, y solo
  cuando el documento está en el host exacto de la app.
- R4 — Los presets pueden traer una URL de ícono explícita; Calendar la usa. El diálogo la
  muestra y, al agregar el preset, ese ícono queda como ícono de la app.
- R5 — El dominio raíz de `IconCache` usa `LinkClassifier.RegistrableDomain` (dominios de
  país).

## Fuera de alcance
- Íconos custom (`IconPath`): no cambian.
- Badges de no leídos dentro del favicon: se acepta el riesgo (ver plan).

## Criterios de aceptación
- [ ] El diálogo muestra los 12 presets con ícono (Calendar con el suyo).
- [ ] Calendar en el dock y la barra del panel muestra el ícono de Calendar tras abrir el panel.
- [ ] Gmail, Drive, WhatsApp, X no cambian de ícono.
- [ ] `dotnet build` sin errores ni warnings nuevos.
