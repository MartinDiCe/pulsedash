// PulseDash demo: "pulsedemo" database with an "orders" collection and a read-only user.
// Runs once, when the MongoDB volume is created (docker-entrypoint-initdb.d).
const demo = db.getSiblingDB('pulsedemo');
demo.createUser({ user: 'pulsedash_reader', pwd: process.env.MONGO_READER_PASSWORD, roles: [{ role: 'read', db: 'pulsedemo' }] });

const customers = Array.from({ length: 20 }, (_, i) => 'C' + String(i + 1).padStart(3, '0'));
const warehouses = ['W01', 'W02', 'W03', 'W04', 'W05'];
const statuses = ['Abierto', 'Preparado', 'Despachado', 'Entregado', 'Entregado', 'Entregado', 'Cancelado'];
const channels = ['Web', 'Tienda', 'Mayorista', 'App'];
const products = ['Yerba 1kg', 'Café 500g', 'Aceite 1,5L', 'Arroz 1kg', 'Fideos 500g', 'Galletitas', 'Agua 2L', 'Detergente', 'Harina 1kg', 'Azúcar 1kg'];
let seed = 42;
const random = () => { seed = (seed * 16807) % 2147483647; return (seed - 1) / 2147483646; };
const pick = list => list[Math.floor(random() * list.length)];

const now = Date.now();
const orders = [];
for (let n = 1; n <= 240; n++) {
  const items = Array.from({ length: 1 + Math.floor(random() * 4) }, () => {
    const quantity = 1 + Math.floor(random() * 20);
    const price = Math.round((300 + random() * 4700) * 100) / 100;
    return { Product: pick(products), Quantity: quantity, Price: price };
  });
  const status = pick(statuses);
  const orderDate = new Date(now - Math.floor(random() * 30 * 24 * 3600 * 1000));
  orders.push({
    OrderCode: 'PD-' + String(10000 + n),
    // A few orders point to a customer that does not exist in SQL: they show up unmatched in the combined report.
    CustomerID: n % 23 === 0 ? 'C099' : pick(customers),
    WarehouseID: pick(warehouses),
    Channel: pick(channels),
    Status: status,
    OrderDate: orderDate,
    DeliveredAt: status === 'Entregado' ? new Date(orderDate.getTime() + (1 + Math.floor(random() * 5)) * 24 * 3600 * 1000) : null,
    Items: items,
    Total: Math.round(items.reduce((sum, i) => sum + i.Quantity * i.Price, 0) * 100) / 100,
  });
}
demo.orders.insertMany(orders);
demo.orders.createIndex({ OrderDate: -1 });
print('pulsedemo.orders: ' + demo.orders.countDocuments() + ' pedidos');
