namespace ReportsDashboard.Domain.Entities;

/// <summary>Tablero (solapa): agrupa reportes en secciones verticales.</summary>
public class Board
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<BoardReport> Reports { get; set; } = [];
}

/// <summary>
/// Ubicación de un reporte en un tablero. Los indicadores son propios de cada ubicación:
/// el mismo reporte puede mostrar indicadores distintos en dos tableros.
/// </summary>
public class BoardReport
{
    public int BoardId { get; set; }
    public int ReportId { get; set; }
    public int Position { get; set; }
    public string Cards { get; set; } = "[]";
}
