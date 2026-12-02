namespace ReportsDashboard.Application.Settings;

/// <summary>Conexión SQL Server de los reportes (cuenta de solo lectura).</summary>
public sealed record SqlConnectionSettings(string? Server, string? Port, string? Database, string? User, string? Password, string? CaFile, bool TrustServerCertificate);

/// <summary>Conexión MongoDB de los reportes. Las opciones inseguras solo se activan de forma explícita.</summary>
public sealed record MongoConnectionSettings(string? Uri, string? Database, string? CaFile, bool AllowInvalidCertificates, bool TlsDisabled, bool AllowUnauthenticated);

/// <summary>Límites de ejecución: filas por foto, filas por página y segundos de espera.</summary>
public sealed record DashboardLimits(int MaxRows, int PageSize, int TimeoutSeconds);
