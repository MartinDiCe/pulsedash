# PulseDash

**Tableros de reportes e indicadores sobre SQL Server y MongoDB, con fotos persistidas y marca blanca.**

PulseDash convierte consultas de solo lectura (T-SQL, búsquedas y agregaciones de MongoDB, o la combinación de ambas) en tableros con indicadores, gráficos de barras y tablas agrupadas. Cada reporte guarda **una foto vigente** de su resultado: los tableros se leen al instante, sin volver a consultar las bases de origen, y las fotos se actualizan a pedido o con una programación (intervalos o cron).

![Armado de un indicador en PulseDash](docs/pulsedash-indicador.gif)

▶ **[Ver el recorrido completo en video (3 min, con subtítulos)](docs/pulsedash-demo.mp4)**: guía del tablero, editor de reportes, armado de un indicador y el resultado en el tablero.

## ¿Para qué sirve?

- Dar visibilidad a datos operativos sin tocar las bases de origen ni darle a nadie acceso de escritura.
- Juntar en un mismo tablero información de SQL Server y de MongoDB, incluso **unida como un JOIN** entre las dos.
- Armar indicadores (conteo, suma, promedio, agrupaciones, umbrales) y tablas con agrupación, filtros, detalle desplegable y exportación a CSV, sin programar.
- Instalarlo con la identidad de cada cliente: nombre, logos y colores se configuran por instalación.

## Funcionalidades

| | |
|---|---|
| **Orígenes** | SQL Server (lotes T-SQL completos, `EXEC` de procedimientos, `OPENQUERY`), MongoDB (sintaxis de Compass: `find` o `aggregate`) y **Combinado** (LEFT/INNER JOIN entre dos reportes o consultas). |
| **Fotos** | Un resultado vigente por reporte, guardado en un almacén propio. Vista previa sin guardar, actualización manual o programada (intervalos o cron de cinco campos). |
| **Tableros** | Solapas con varios reportes; cada ubicación tiene sus propios indicadores. Refresco automático en pantalla. |
| **Indicadores** | Conteo, suma y promedio con condiciones Y/O, agrupación y umbral; tablas con GROUP BY, columnas calculadas, HAVING, filtros desplegables, orden y exportación. |
| **Seguridad** | Cuentas de solo lectura verificadas al arrancar, bloqueo de escrituras en el texto de las consultas, TLS en las conexiones y credenciales que nunca llegan al navegador. |
| **Interfaz** | Español, inglés, portugués, francés y alemán; tema claro, oscuro o automático; diseño adaptable a pantallas chicas. |

## Stack

| Capa | Tecnología |
|---|---|
| Front | Angular 22 (zoneless, componentes standalone), TypeScript, CSS con variables de tema; servido por nginx. |
| API | .NET 10 / ASP.NET Core, arquitectura limpia pragmática (Api · Application · Domain · Infrastructure), servicios reactivos con System.Reactive, EF Core, Serilog, Swagger, xUnit. |
| Datos de origen | SQL Server (Microsoft.Data.SqlClient) y MongoDB (MongoDB.Driver). |
| Almacén | SQL Server (por defecto, un contenedor SQL Server Express incluido en el compose). |
| Despliegue | Docker y Docker Compose. |

```
navegador ──► frontend (nginx :4300) ──/api──► backend (.NET :3000) ──► store (SQL Server: reportes, fotos, tableros)
                                                      │
                                                      └──► bases de origen (SQL Server / MongoDB, solo lectura)
```

## Estructura

```
pulsedash/
├── frontend/      Angular + nginx (README propio)
├── backend/       API .NET 10 + pruebas (README propio)
├── demo/          entorno de prueba con datos ficticios (README propio)
├── branding/      logos e ícono de esta instalación (fuera de Git)
├── certs/         certificados de CA para TLS (fuera de Git)
├── compose.yaml   frontend + backend + store
└── .env.example   configuración de ejemplo
```

## Instalación

Requisitos: Docker con Docker Compose (Docker Desktop en Windows o macOS).

1. Copiar la configuración de ejemplo y completarla:
   ```bash
   cp .env.example .env
   ```
   - `DB_SERVER`, `DB_NAME`, `DB_USER`, `DB_PASSWORD`: SQL Server de los reportes, con una cuenta **de solo lectura** (no `sa`).
   - `MONGO_URI` y `MONGO_DB` (opcional): MongoDB con un usuario de rol `read`.
   - `STORE_SA_PASSWORD`: contraseña del SQL Server local que guarda reportes y fotos (8+ caracteres con mayúsculas, minúsculas y números).
2. Levantar todo:
   ```bash
   docker compose up -d --build
   ```
3. Abrir **http://127.0.0.1:4300**. La documentación de la API está en http://127.0.0.1:4301/swagger.

Para detener: `docker compose down`. Los volúmenes conservan reportes, fotos y tableros; `docker compose down -v` los borra.

### Probar con datos de ejemplo

Para verlo funcionando sin bases propias, la demo levanta un SQL Server y un MongoDB con datos ficticios, el parámetro de conexiones y un tablero con reportes SQL, MongoDB y combinados:

```bash
sh demo/start.sh        # o ./demo/start.ps1 en Windows
```

Queda en http://127.0.0.1:4310. Detalles en [demo/README.md](demo/README.md).

### Levantar los servicios uno a uno

Cada parte tiene su propio `Dockerfile` y puede construirse y correrse por separado:

```bash
docker compose up -d store                # almacén SQL Server
docker compose up -d --build backend      # API .NET (espera al almacén)
docker compose up -d --build frontend     # interfaz (nginx, reenvía /api al backend)
```

Sin compose, o en otro servidor, ver [backend/README.md](backend/README.md) y [frontend/README.md](frontend/README.md): la API solo necesita la cadena del almacén y las variables de conexión, y el front solo necesita `API_URL`.

## Configuración

Toda la configuración vive en `.env` (ver `.env.example`, comentado). Lo principal:

- **Conexiones de origen:** variables `DB_*` y `MONGO_*`, o el parámetro `DashboardConnections` en `dbo.Parameter`. Ver [backend/README.md](backend/README.md#conexiones).
- **TLS:** activo siempre; certificados de CA en `certs/`. Opciones explícitas para servidores que no se pueden modificar, con aviso de **seguridad reducida** en el tablero.
- **Límites:** `MAX_ROWS`, `PAGE_SIZE`, `QUERY_TIMEOUT_SECONDS`.
- **Almacén:** el contenedor `store` por defecto, u otro SQL Server con `DASHBOARD_STORE_CONNECTION`.

### Marca blanca

| Variable | Uso |
|---|---|
| `BRAND_NAME` / `BRAND_SUBTITLE` / `BRAND_TITLE` | Nombre, subtítulo y título de la pestaña |
| `BRAND_LOGO` / `BRAND_PARTNER_LOGO` / `BRAND_FAVICON` | Archivos dentro de `branding/` |
| `BRAND_COLOR` / `BRAND_NAV_COLOR` | Color principal y secundario en hexadecimal; los demás tonos se derivan, también en el tema oscuro |

### Guía para usuarios

La primera vez que alguien abre el tablero, y la primera vez que abre el editor de reportes, aparece una guía paso a paso que resalta cada parte y explica para qué sirve. Se puede saltar en cualquier momento, no vuelve a aparecer sola y se repite con el botón **Guía**. Por instalación, `PULSEDASH_TOUR` en `.env` elige `auto` (por defecto), `manual` (solo con el botón) u `off` (sin guía).

Sin estas variables se usa la marca neutra PulseDash. Los cambios se aplican con `docker compose up -d --force-recreate backend`.

## Seguridad y alcance

PulseDash se publica solo en `127.0.0.1` y **no tiene autenticación**: no exponerlo en una red sin poner delante un proxy con login. Las cuentas de origen deben ser de solo lectura; las validaciones del texto de las consultas ayudan, pero la barrera real es el permiso de la cuenta.

## Licencia

[MIT](LICENSE) © 2026 Martin Diaz. Podés usarlo, modificarlo y distribuirlo, también con fines comerciales, conservando el aviso de copyright y la licencia.

## Contacto

**Martin Diaz**
- Email: [mdice@diceprojects.com](mailto:mdice@diceprojects.com)
- GitHub: [github.com/MartinDiCe](https://github.com/MartinDiCe)
- LinkedIn: [ar.linkedin.com/in/m-diaz-c](https://ar.linkedin.com/in/m-diaz-c)

Para reportar errores o proponer mejoras, abrí un issue en el repositorio o escribime por cualquiera de estos medios.
