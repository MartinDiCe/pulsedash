-- PulseDash demo: source database with sample data, the parameter table with the connections JSON and two logins.
-- Run by the demo-sql-init container with sqlcmd variables BOOT_PASSWORD, READER_PASSWORD and MONGO_READER_PASSWORD.
-- Idempotent: safe to run on every start.
SET NOCOUNT ON;
IF DB_ID('PulseDemo') IS NULL CREATE DATABASE PulseDemo;
GO
USE PulseDemo;
GO
IF OBJECT_ID('dbo.Warehouse') IS NULL
BEGIN
  CREATE TABLE dbo.Warehouse (WarehouseID VARCHAR(5) PRIMARY KEY, Name NVARCHAR(80) NOT NULL, City NVARCHAR(60) NOT NULL, Country NVARCHAR(40) NOT NULL);
  INSERT dbo.Warehouse VALUES
    ('W01', N'Depósito Central', N'Buenos Aires', N'Argentina'), ('W02', N'Depósito Norte', N'Córdoba', N'Argentina'),
    ('W03', N'Centro Logístico Sur', N'Rosario', N'Argentina'), ('W04', N'Hub Montevideo', N'Montevideo', N'Uruguay'),
    ('W05', N'Hub Santiago', N'Santiago', N'Chile');
END
IF OBJECT_ID('dbo.Customer') IS NULL
BEGIN
  CREATE TABLE dbo.Customer (CustomerID VARCHAR(5) PRIMARY KEY, Name NVARCHAR(80) NOT NULL, Segment NVARCHAR(30) NOT NULL,
    City NVARCHAR(60) NOT NULL, Country NVARCHAR(40) NOT NULL, CreditLimit DECIMAL(12,2) NOT NULL, Active BIT NOT NULL);
  INSERT dbo.Customer VALUES
    ('C001', N'Almacén Don Pepe', N'Minorista', N'Buenos Aires', N'Argentina', 150000, 1),
    ('C002', N'Supermercados del Plata', N'Cadena', N'La Plata', N'Argentina', 2500000, 1),
    ('C003', N'Farmacia Central', N'Minorista', N'Córdoba', N'Argentina', 300000, 1),
    ('C004', N'Distribuidora Andina', N'Mayorista', N'Mendoza', N'Argentina', 1800000, 1),
    ('C005', N'Kiosco La Esquina', N'Minorista', N'Rosario', N'Argentina', 80000, 1),
    ('C006', N'Mercado Oriental', N'Cadena', N'Montevideo', N'Uruguay', 2100000, 1),
    ('C007', N'Ferretería El Tornillo', N'Minorista', N'Salta', N'Argentina', 220000, 1),
    ('C008', N'Logística Pacífico', N'Mayorista', N'Santiago', N'Chile', 3200000, 1),
    ('C009', N'Tienda Online Nube', N'E-commerce', N'Buenos Aires', N'Argentina', 950000, 1),
    ('C010', N'Hipermercado Sur', N'Cadena', N'Bahía Blanca', N'Argentina', 2800000, 1),
    ('C011', N'Vinoteca Malbec', N'Minorista', N'Mendoza', N'Argentina', 180000, 1),
    ('C012', N'Mayorista del Litoral', N'Mayorista', N'Santa Fe', N'Argentina', 1500000, 1),
    ('C013', N'Market Express', N'E-commerce', N'Córdoba', N'Argentina', 640000, 1),
    ('C014', N'Autoservicio La Familia', N'Minorista', N'Tucumán', N'Argentina', 120000, 0),
    ('C015', N'Cadena Austral', N'Cadena', N'Neuquén', N'Argentina', 1900000, 1),
    ('C016', N'Importadora Río', N'Mayorista', N'Montevideo', N'Uruguay', 2700000, 1),
    ('C017', N'Shop Andes', N'E-commerce', N'Santiago', N'Chile', 870000, 1),
    ('C018', N'Despensa San Martín', N'Minorista', N'Paraná', N'Argentina', 95000, 1),
    ('C019', N'Supermercado Patagonia', N'Cadena', N'Comodoro Rivadavia', N'Argentina', 1600000, 1),
    ('C020', N'Compras Ya', N'E-commerce', N'Rosario', N'Argentina', 720000, 1);
END
IF OBJECT_ID('dbo.Parameter') IS NULL
  CREATE TABLE dbo.Parameter (ParameterID NVARCHAR(100) NOT NULL PRIMARY KEY, ParameterValue NVARCHAR(MAX) NULL);
GO
-- Connections JSON read at startup by the bootstrap account. The report account comes from here, not from .env.
DELETE dbo.Parameter WHERE ParameterID = N'DashboardConnections';
INSERT dbo.Parameter (ParameterID, ParameterValue) VALUES (N'DashboardConnections', N'{
  "sql": { "server": "store", "port": 1433, "database": "PulseDemo", "user": "pulsedash_reader", "password": "$(READER_PASSWORD)", "trustServerCertificate": true },
  "mongo": { "uri": "mongodb://pulsedash_reader:$(MONGO_READER_PASSWORD)@demo-mongo:27017/pulsedemo?authSource=pulsedemo", "database": "pulsedemo", "tls": false }
}');
GO
USE master;
IF SUSER_ID('pulsedash_boot') IS NULL CREATE LOGIN pulsedash_boot WITH PASSWORD = '$(BOOT_PASSWORD)', DEFAULT_DATABASE = PulseDemo, CHECK_POLICY = OFF;
ELSE ALTER LOGIN pulsedash_boot WITH PASSWORD = '$(BOOT_PASSWORD)';
IF SUSER_ID('pulsedash_reader') IS NULL CREATE LOGIN pulsedash_reader WITH PASSWORD = '$(READER_PASSWORD)', DEFAULT_DATABASE = PulseDemo, CHECK_POLICY = OFF;
ELSE ALTER LOGIN pulsedash_reader WITH PASSWORD = '$(READER_PASSWORD)';
GO
USE PulseDemo;
-- Bootstrap account: can only read the parameter table.
IF USER_ID('pulsedash_boot') IS NULL CREATE USER pulsedash_boot FOR LOGIN pulsedash_boot;
GRANT SELECT ON dbo.Parameter TO pulsedash_boot;
-- Report account: reads every table except the one holding credentials.
IF USER_ID('pulsedash_reader') IS NULL CREATE USER pulsedash_reader FOR LOGIN pulsedash_reader;
ALTER ROLE db_datareader ADD MEMBER pulsedash_reader;
DENY SELECT ON dbo.Parameter TO pulsedash_reader;
GO
PRINT 'PulseDemo listo';
