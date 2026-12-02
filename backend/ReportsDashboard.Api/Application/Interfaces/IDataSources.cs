using System.Text.Json.Nodes;

namespace ReportsDashboard.Application.Interfaces;

/// <summary>Filas devueltas por un origen y lo que tardó la consulta.</summary>
public sealed record SourceRows(List<JsonObject> Rows, long QueryDurationMs);

/// <summary>Ejecuta lotes T-SQL de solo lectura con la cuenta de reportes.</summary>
public interface ISqlQuerySource
{
    /// <summary>Ejecuta el lote y devuelve el último conjunto de resultados.</summary>
    Task<SourceRows> RunAsync(string query, string? database, CancellationToken cancellationToken);
    /// <summary>Bases que la cuenta puede abrir (sin las del sistema), para las sugerencias del editor.</summary>
    Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken);
}

/// <summary>Ejecuta búsquedas y agregaciones de MongoDB escritas con la sintaxis de Compass.</summary>
public interface IMongoQuerySource
{
    /// <summary>Valida la consulta y devuelve su texto normalizado.</summary>
    string Validate(string? text);
    Task<SourceRows> RunAsync(string text, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> ListCollectionsAsync(string? database, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken);
}
