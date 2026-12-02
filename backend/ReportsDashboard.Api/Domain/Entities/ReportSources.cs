namespace ReportsDashboard.Domain.Entities;

/// <summary>Orígenes de datos de un reporte.</summary>
public static class ReportSources
{
    public const string Sql = "sql";
    public const string Mongo = "mongo";
    /// <summary>Combinado: une dos lados (reportes o consultas propias) como un JOIN.</summary>
    public const string Join = "join";

    public static bool IsValid(string? value) => value is Sql or Mongo or Join;
}
