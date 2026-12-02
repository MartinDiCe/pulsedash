# PulseDash · Backend (.NET 10)

API de PulseDash: ejecuta las consultas de los reportes con cuentas de solo lectura, guarda la foto vigente de cada uno, calcula los indicadores y administra los tableros.

## Arquitectura

Arquitectura limpia pragmática en un solo proyecto web, separada por carpetas:

| Carpeta | Responsabilidad |
|---|---|
| `Api/` | Controladores REST (documentados en Swagger), `ExceptionMiddleware` (toda excepción → `{ message, correlationId }` sin credenciales) y `CorrelationIdMiddleware`. |
| `Application/` | Servicios de caso de uso que devuelven `IObservable<T>` y se ejecutan a través de `IServiceExecutor` (System.Reactive), DTOs, interfaces y ajustes. |
| `Domain/` | Entidades (`Report`, `ReportRow`, `Board`, `BoardReport`) y reglas puras: validación de solo lectura de T-SQL, motor de combinados (JOIN), cálculo de indicadores y programación. |
| `Infrastructure/` | EF Core sobre SQL Server (almacén), orígenes de datos SQL Server y MongoDB, resolución y verificación de conexiones, secretos ocultos en respuestas y el programador de ejecuciones. |
| `Configuration/` | Registro de dependencias, Swagger, Serilog y archivos de marca. |

`ReportsDashboard.Tests/` contiene las pruebas xUnit de las reglas de dominio y del intérprete de consultas MongoDB. Corren en cada construcción de la imagen.

## Ejecutar

### Con Docker (recomendado)

```bash
docker build -t pulsedash-api .
docker run -d -p 127.0.0.1:4301:3000 --env-file ../.env \
  -e DASHBOARD_STORE_CONNECTION="Server=...;Database=ReportsDashboard;User ID=...;Password=...;Encrypt=True" \
  -v "$PWD/../certs:/certs:ro" -v "$PWD/../branding:/branding:ro" pulsedash-api
```

Desde la carpeta del proyecto, `docker compose up -d --build backend` hace lo mismo y además levanta el almacén.

### Local

Requiere el SDK de .NET 10.

```bash
dotnet test ReportsDashboard.slnx
DASHBOARD_STORE_CONNECTION="..." dotnet run --project ReportsDashboard.Api --urls http://localhost:4301
```

La API queda en `http://localhost:4301`, Swagger en `/swagger` y el estado en `/health`.

## Endpoints principales

| Método y ruta | Uso |
|---|---|
| `GET /api/config` | Límites, bases activas, estado de las conexiones y avisos de seguridad (sin credenciales). |
| `GET /api/branding` | Marca blanca de la instalación. |
| `GET/POST /api/reports`, `PUT /api/reports/{id}` | Reportes. |
| `POST /api/reports/{id}/execute` | Ejecuta la consulta y reemplaza la foto. |
| `GET /api/reports/{id}/rows?page=` · `GET /api/reports/{id}/summary?boardId=` | Filas de la foto e indicadores. |
| `POST /api/preview` · `GET /api/preview/{token}/rows` · `POST /api/reports/{id}/commit-preview` | Vista previa sin guardar y su conversión en foto. |
| `POST /api/summary-preview` | Indicadores calculados sin guardarlos. |
| `GET/POST/PUT/DELETE /api/boards…` | Tableros y ubicación de reportes. |
| `GET /api/sql/databases` · `/api/mongo/databases` · `/api/mongo/collections` | Sugerencias para el editor. |

## Configuración

Variables de entorno (en Docker, desde `.env`):

| Variable | Uso |
|---|---|
| `DASHBOARD_STORE_CONNECTION` | **Obligatoria.** SQL Server del almacén, con una cuenta que pueda crear tablas en esa base. La base se crea si la cuenta tiene permiso; el esquema `dash` se crea o completa en cada arranque. |
| `DB_SERVER`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD` | SQL Server de los reportes (cuenta de solo lectura; `sa` se rechaza). |
| `MONGO_URI`, `MONGO_DB` | MongoDB de los reportes (usuario con rol `read`). |
| `MAX_ROWS`, `PAGE_SIZE`, `QUERY_TIMEOUT_SECONDS` | Límites (2000, 50 y 20 por defecto). |
| `DB_TLS_CA_FILE`, `DB_TRUST_SERVER_CERTIFICATE`, `MONGO_TLS_CA_FILE`, `MONGO_TLS_ALLOW_INVALID_CERTIFICATES`, `MONGO_TLS_DISABLED`, `MONGO_ALLOW_UNAUTHENTICATED` | TLS y opciones para servidores que no se pueden modificar. |
| `BRAND_*`, `BRANDING_DIR` | Marca blanca y carpeta de logos (`/branding`). |
| `SNAPSHOT_DB` | Archivo SQLite de la versión anterior a importar (opcional). |
| `LOG_LEVEL` | `Debug`, `Information` (por defecto) o `Warning`. |

### Conexiones

Al arrancar, la cuenta SQL de las variables `DB_*` lee `dbo.Parameter` (si existe): el parámetro `DashboardConnections` (nombre configurable con `DASHBOARD_CONNECTIONS_PARAMETER`) puede reemplazar las secciones `sql` y/o `mongo`, y `DashboardConfig` puede fijar los límites.

```json
{
  "sql":   { "server": "sql.empresa.local", "port": 1433, "database": "MiBase", "user": "dashboard_reader", "password": "…", "caFile": "/certs/sql-ca.pem", "trustServerCertificate": false },
  "mongo": { "uri": "mongodb://dashboard_reader:…@mongo.empresa.local:27017/?authSource=MiBase", "database": "MiBase", "caFile": "/certs/mongo-ca.pem", "allowInvalidCertificates": false }
}
```

Después se verifica que la cuenta de reportes sea de solo lectura (no `sysadmin`, `db_owner` ni `db_datawriter`) y que el usuario de MongoDB no tenga acciones de escritura. Si algo falla, ese origen queda deshabilitado con el motivo visible en el tablero y el resto sigue funcionando. El valor del parámetro se guarda en texto plano: la API rechaza los reportes que consultan `Parameter` y reemplaza por `***` cualquier secreto conocido que aparezca en un resultado o un error. Para cerrarlo del todo: `DENY SELECT ON dbo.Parameter TO dashboard_reader;`.

### TLS

Las conexiones a SQL Server y MongoDB usan TLS y validan el certificado. Para una CA interna, copiar su certificado PEM en `certs/` (se agrega a los certificados de confianza del contenedor al arrancar) e indicarlo en `DB_TLS_CA_FILE` o `MONGO_TLS_CA_FILE`. Para servidores que no se pueden cambiar:

| Variable | En `DashboardConnections` | Efecto |
|---|---|---|
| `DB_TRUST_SERVER_CERTIFICATE=true` | `sql.trustServerCertificate: true` | SQL cifrado sin verificar el certificado |
| `MONGO_TLS_DISABLED=true` | `mongo.tls: false` | MongoDB sin cifrar |
| `MONGO_ALLOW_UNAUTHENTICATED=true` | `mongo.allowUnauthenticated: true` | MongoDB sin usuario |

Con cualquiera de ellas activa, el tablero muestra un aviso de **seguridad reducida**.

## Reglas de las consultas

- **SQL Server:** se aceptan lotes completos (comentarios, `;`, `SET`, `DECLARE`, CTEs, `#temporales`, `@variables de tabla`, `OPENQUERY`, `EXEC`); el reporte toma el último resultado. Se rechazan escrituras fuera de `#…`/`@…` (también dentro de `OPENQUERY`), DDL, `GRANT`/`DENY`, `BACKUP`, `DBCC`, `USE` y similares. Cada sesión usa `ARITHABORT ON`, como SSMS. Un reporte puede apuntar a otra base del mismo servidor (salvo las del sistema), donde la cuenta también debe ser de solo lectura.
- **MongoDB:** colección y búsqueda (filtro, proyección, orden, límite) o pipeline de agregación, escritos como en Compass (`{OrderDate: {$gte: ISODate('2026-12-01')}}`) o en JSON. El lector solo admite literales y constructores BSON: nunca ejecuta código. Se rechazan `$out`, `$merge`, `$where`, `$function` y `$accumulator`, y las bases `admin`, `local` y `config`.
- **Combinado:** une dos lados (un reporte existente o una consulta propia) por uno o más pares de campos, como `LEFT` o `INNER JOIN`. Las claves se comparan como texto sin mayúsculas ni espacios en los extremos; una columna repetida recibe el prefijo `busqueda_`. Por defecto actualiza antes los reportes de origen.
- **Límites:** una consulta que supera `MAX_ROWS` filas se rechaza; el timeout corta las consultas largas.

## Almacén y migración

Reportes, filas de las fotos y tableros viven en el esquema `dash` (EF Core). Cada foto se reemplaza en una transacción con carga masiva, así nunca se ve a medias. Si el almacén está vacío y existe el SQLite de la versión anterior (`SNAPSHOT_DB`), se importa una sola vez conservando los identificadores.

## Licencia y contacto

[MIT](../LICENSE) © 2026 Martin Diaz · [mdice@diceprojects.com](mailto:mdice@diceprojects.com) · [GitHub](https://github.com/MartinDiCe) · [LinkedIn](https://ar.linkedin.com/in/m-diaz-c)
