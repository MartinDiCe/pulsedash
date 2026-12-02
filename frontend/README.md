# PulseDash · Frontend (Angular)

Interfaz de PulseDash: tableros con solapas, editor de reportes (SQL Server, MongoDB y combinados), indicadores, tablas agrupadas, vistas previas, cinco idiomas y tema claro/oscuro.

## Stack

- **Angular 22** sin zone.js (zoneless) y con componentes standalone. Las pantallas se redibujan explícitamente con `ChangeDetectorRef.detectChanges()` después de cada respuesta o evento.
- **TypeScript** y **CSS** con variables de tema; sin librerías de UI.
- **nginx** para servir el build y reenviar `/api`, `/branding` y `/swagger` al backend.

## Estructura

| Ruta | Contenido |
|---|---|
| `src/app/app.ts` · `app.html` · `app.css` | Tablero, editor de reportes y barra superior. |
| `src/app/shared/` | Componentes reutilizables: diálogos, avisos, selector de reportes, tarjeta de indicador, tabla agrupada y ayuda `?`. |
| `src/app/i18n/` | Servicio de idiomas, pipe `t` y diccionarios (`dictionaries/en.ts`, `pt.ts`, `fr.ts`, `de.ts`). |
| `src/styles.css` | Tokens de diseño (colores, radios, sombras, tipografía) para el tema claro y el oscuro. |
| `nginx.conf.template` | Configuración de nginx; `API_URL` indica dónde está el backend. |

## Desarrollo local

Requiere Node 24 y el backend corriendo en `http://localhost:4301` (por ejemplo, `docker compose up -d backend` desde la carpeta del proyecto).

```bash
npm install
npm start          # http://localhost:4200, con /api reenviado al backend (proxy.conf.json)
npm run build      # build de producción en dist/
```

## Docker

```bash
docker build -t pulsedash-frontend .
docker run -d -p 127.0.0.1:4300:80 -e API_URL=http://<host-del-backend>:3000 pulsedash-frontend
```

Dentro del compose del proyecto: `docker compose up -d --build frontend`.

## Idiomas

Español, inglés, portugués, francés y alemán. El idioma se elige en la barra superior, se recuerda en el navegador y la primera vez se toma el del sistema. Fechas y números siguen el idioma.

El texto en español es la clave de traducción:

```html
<button>{{ 'Refrescar tablero' | t }}</button>
<p>{{ 'Foto vigente: {date} · {rows} filas' | t:{date: fecha, rows: total} }}</p>
```

En código: `this.i18n.t('Texto en español', { param: valor })`. Al agregar un texto, sumar su traducción a los cuatro diccionarios.

## Guía para usuarios

`shared/ui-tour.component.ts` es un recorrido guiado propio (sin librerías): oscurece la página, resalta cada elemento y lo explica en un globo con Anterior, Siguiente y Saltar (también con ← → y Esc). Hay dos recorridos definidos en `app.ts`: `boardTour` (tablero) y `editorTour` (editor de reportes). Cada paso indica un selector CSS (o `data-tour="…"` en la plantilla), un título y un texto en español que se traduce con los diccionarios.

Cada guía se abre sola la primera vez y queda marcada en el navegador (`pulsedash.tour.board` y `pulsedash.tour.editor`); el botón **Guía** la repite. `PULSEDASH_TOUR` en el backend (`auto`, `manual`, `off`) define el comportamiento por instalación.

## Tema y marca blanca

- **Tema:** el botón de la barra alterna automático → claro → oscuro. En automático sigue al sistema operativo.
- **Colores:** la marca define `--brand` y `--nav` (desde `BRAND_COLOR` y `BRAND_NAV_COLOR` del backend); los demás tonos se derivan con `color-mix()`. Para cambiar el diseño base, editar los tokens de `src/styles.css`. Ningún componente usa colores fijos de marca.
- **Tipografía:** Inter variable (Google Fonts), con números de ancho fijo para tablas e indicadores.

## Detalles

- Una pestaña abierta detecta un deploy nuevo comparando el bundle de `index.html` (nunca se cachea) y se recarga sola; si hay un editor abierto, avisa antes.
- Los mensajes de error de la API llegan en español y se traducen cuando coinciden con un texto del diccionario.

## Licencia y contacto

[MIT](../LICENSE) © 2026 Martin Diaz · [mdice@diceprojects.com](mailto:mdice@diceprojects.com) · [GitHub](https://github.com/MartinDiCe) · [LinkedIn](https://ar.linkedin.com/in/m-diaz-c)
