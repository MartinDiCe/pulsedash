namespace ReportsDashboard.Application.DTOs;

/// <summary>Configuración visible en el front: límites, bases activas y problemas de conexión, sin credenciales.</summary>
public sealed record ConfigDto(int MaxRows, int PageSize, int TimeoutSeconds, string? Database, string ConfigSource, string ConnectionsSource,
    bool Configured, string ConnectionProblem, string? MongoDatabase, bool MongoConfigured, string MongoProblem, IReadOnlyList<string> SecurityWarnings);

/// <summary>Marca blanca: nombre, logos y colores de esta instalación.</summary>
public sealed record BrandingDto(string Name, string Subtitle, string Title, string Logo, string PartnerLogo, string Favicon, string Color, string NavColor);

