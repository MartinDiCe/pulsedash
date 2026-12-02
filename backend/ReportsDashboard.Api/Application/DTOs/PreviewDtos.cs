using System.Text.Json.Nodes;
using ReportsDashboard.Domain.Rules;

namespace ReportsDashboard.Application.DTOs;

/// <summary>Consulta a ejecutar sin guardar reporte ni foto.</summary>
public sealed record PreviewRequest(string? Source, string? Query, string? SqlDatabase);

/// <summary>Vista previa temporal (vence a los diez minutos): sus filas se piden por página con el token.</summary>
public sealed record PreviewDto(string Token, int RowCount, long QueryDurationMs, long TotalDurationMs, int PageSize, JoinInfo? JoinInfo);

/// <summary>Convierte la vista previa en la foto del reporte sin volver a consultar el origen.</summary>
public sealed record CommitPreviewRequest(string? Token);

/// <summary>Indicadores calculados sin guardarlos, sobre una vista previa (<c>Token</c>) o sobre la foto de un reporte.</summary>
public sealed record SummaryPreviewRequest(JsonArray? Cards, string? Token, int? ReportId);
