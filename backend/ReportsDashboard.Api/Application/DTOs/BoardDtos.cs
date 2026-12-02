using System.Text.Json.Nodes;

namespace ReportsDashboard.Application.DTOs;

/// <summary>Tablero con sus reportes en orden.</summary>
public sealed record BoardDto(int Id, string Name, List<BoardReportDto> Reports);

/// <summary>Ubicación de un reporte en un tablero, con los indicadores propios de esa ubicación.</summary>
public sealed record BoardReportDto(int ReportId, int Position, JsonNode? Cards);

/// <summary>Nombre de un tablero.</summary>
public sealed record BoardNameRequest(string? Name);

/// <summary>Agrega un reporte existente al tablero.</summary>
public sealed record AddBoardReportRequest(int ReportId, JsonNode? Cards);

/// <summary>Cambia los indicadores o la posición de un reporte en el tablero.</summary>
public sealed record UpdateBoardReportRequest(JsonNode? Cards, int? Position);
