namespace ReportsDashboard.Domain.Entities;

/// <summary>
/// Reporte: la consulta de origen, su programación y los datos de su única foto vigente.
/// Los indicadores (<see cref="Cards"/>) se guardan como JSON porque los define y lee el front.
/// </summary>
public class Report
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Origen de datos: <see cref="ReportSources"/>.</summary>
    public string Source { get; set; } = ReportSources.Sql;
    /// <summary>Base SQL alternativa del mismo servidor; <c>null</c> usa la configurada.</summary>
    public string? SqlDatabase { get; set; }
    public string Query { get; set; } = "";
    public string Cards { get; set; } = "[]";
    public DateTime? RefreshedAt { get; set; }
    public int RowTotal { get; set; }
    public int? QueryDurationMs { get; set; }
    public int? TotalDurationMs { get; set; }
    /// <summary><c>off</c>, un intervalo (<c>5m</c>, <c>1h</c>…) o <c>cron:</c> con cinco campos.</summary>
    public string Schedule { get; set; } = "off";
    public string? ScheduleError { get; set; }
    public DateTime? ScheduleAttemptAt { get; set; }
}
