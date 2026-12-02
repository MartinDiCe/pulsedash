#!/bin/sh
# PulseDash demo: creates the sample reports (SQL Server, MongoDB and combined) and the "Demo PulseDash" board through
# the API, exactly like a user would. Runs once: if the board already exists it does nothing.
set -eu
API=${API:-http://backend:3000}
cd "$(dirname "$0")"

echo "Esperando la API y las conexiones de la demo…"
i=0
until curl -sf "$API/api/config" | grep -q '"configured":true' && curl -sf "$API/api/config" | grep -q '"mongoConfigured":true'; do
  i=$((i + 1))
  if [ "$i" -gt 90 ]; then echo "La API no quedó lista:"; curl -s "$API/api/config"; exit 1; fi
  sleep 2
done

if curl -sf "$API/api/boards" | grep -q '"name":"Demo PulseDash"'; then echo "La demo ya estaba cargada."; exit 0; fi

call() { curl -sf -X "$1" -H 'Content-Type: application/json' --data-binary "@$3" "$API$2"; }
id_of() { sed -n 's/^{"id":\([0-9]*\).*/\1/p'; }
report() {
  printf '{"name":"%s"}' "$1" > /tmp/name.json
  id=$(call POST /api/reports /tmp/name.json | id_of)
  sed "s/__ORDERS__/${ORDERS:-0}/" "$2" > /tmp/report.json
  call PUT "/api/reports/$id" /tmp/report.json > /dev/null
  printf '{}' > /tmp/empty.json
  call POST "/api/reports/$id/execute" /tmp/empty.json > /dev/null
  echo "$id"
}

CUSTOMERS=$(report "Clientes (SQL Server)" report-sql.json)
echo "Reporte SQL: $CUSTOMERS"
ORDERS=$(report "Pedidos (MongoDB)" report-mongo.json)
echo "Reporte MongoDB: $ORDERS"
COMBINED=$(report "Pedidos con cliente (combinado)" report-join.json)
echo "Reporte combinado: $COMBINED"

# The API creates a first empty board: it becomes the demo board.
BOARD=$(curl -sf "$API/api/boards" | sed -n 's/^\[{"id":\([0-9]*\).*/\1/p')
printf '{"name":"Demo PulseDash"}' > /tmp/board.json
call PUT "/api/boards/$BOARD" /tmp/board.json > /dev/null
for pair in "$CUSTOMERS:cards-sql.json" "$ORDERS:cards-mongo.json" "$COMBINED:cards-join.json"; do
  printf '{"reportId":%s,"cards":%s}' "${pair%%:*}" "$(cat "${pair#*:}")" > /tmp/link.json
  call POST "/api/boards/$BOARD/reports" /tmp/link.json > /dev/null
done
echo "Demo lista: tablero \"Demo PulseDash\" con 3 reportes."
