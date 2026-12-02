namespace ReportsDashboard.Domain.Entities;

/// <summary>Una fila de la foto vigente de un reporte, guardada como JSON.</summary>
public class ReportRow
{
    public int ReportId { get; set; }
    public int RowNumber { get; set; }
    public string Body { get; set; } = "{}";
}
