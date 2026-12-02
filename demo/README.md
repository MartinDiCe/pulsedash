# PulseDash · Demo con datos de prueba

Levanta PulseDash completo con datos ficticios, sin conectarse a ninguna base real: sirve para conocer el producto, mostrarlo o probar cambios.

## Qué incluye

| Pieza | Contenido |
|---|---|
| **SQL Server** (`PulseDemo`) | Tablas `Customer` (20 clientes de cuatro segmentos y tres países) y `Warehouse` (5 depósitos), y `dbo.Parameter` con el JSON `DashboardConnections`. |
| **Cuentas SQL** | `pulsedash_boot` solo puede leer `dbo.Parameter` (cuenta de arranque del `.env`). `pulsedash_reader` lee todas las tablas excepto `Parameter` (cuenta de reportes, definida en el JSON). Es el esquema recomendado para producción. |
| **MongoDB** (`pulsedemo.orders`) | 240 pedidos de los últimos 30 días, con estado, canal, depósito, ítems y total. Usuario `pulsedash_reader` con rol `read`. Algunos pedidos apuntan a un cliente que no existe en SQL, para ver el caso sin pareja en el combinado. |
| **Reportes** | **Clientes (SQL Server)**: consulta T-SQL, programada cada hora. **Pedidos (MongoDB)**: búsqueda con sintaxis de Compass, cada 30 minutos. **Pedidos con cliente (combinado)**: `LEFT JOIN` del reporte de pedidos con una consulta SQL de clientes por `CustomerID`. |
| **Tablero** "Demo PulseDash" | Indicadores agrupados (clientes por segmento, crédito por país con filtro, ventas por estado, pedidos por canal, pedidos abiertos, pedidos sin cliente) y una tabla agrupada por segmento y estado con filtros, detalle y totales. |

## Uso

Requiere Docker. Desde la carpeta `pulsedash/`:

```bash
sh demo/start.sh          # Linux, macOS o Git Bash
```
```powershell
./demo/start.ps1          # Windows PowerShell
```

Abrir **http://127.0.0.1:4310** (API y Swagger en http://127.0.0.1:4311/swagger). La primera vez tarda unos minutos: descarga las imágenes, crea las bases y carga los reportes. Para seguir la carga: `docker compose -p pulsedash-demo logs -f demo-seed`.

La demo corre como un proyecto Docker aparte (`pulsedash-demo`), en otros puertos y con sus propios volúmenes: no toca una instalación real de PulseDash en la misma máquina.

| Acción | Comando |
|---|---|
| Detener | `docker compose -p pulsedash-demo -f compose.yaml -f demo/compose.demo.yaml down` |
| Borrar todo y empezar de cero | lo mismo con `down -v`, y borrar `demo/.env` |

## Contraseñas

`start.sh`/`start.ps1` generan `demo/.env` con contraseñas aleatorias la primera vez. Ese archivo queda solo en tu equipo (Git lo ignora), y el repositorio no incluye ninguna clave. Las bases de la demo no se publican fuera de la red de Docker. Al usar un servidor sin TLS ni certificado válido, el tablero muestra el aviso de **seguridad reducida**, como ocurriría en una instalación real con esas opciones.

## Cómo está armada

- `compose.demo.yaml` se suma a `compose.yaml`. La base `PulseDemo` vive en el mismo SQL Server que el almacén del dashboard, para no sumar otro contenedor.
- `sql/init.sql` crea la base, los datos, el parámetro y las cuentas. Es idempotente y corre en cada arranque.
- `mongo/init.js` crea la colección y el usuario de lectura. Corre solo cuando se crea el volumen.
- `seed/seed.sh` crea los reportes y el tablero a través de la API, igual que un usuario. Corre una sola vez.
