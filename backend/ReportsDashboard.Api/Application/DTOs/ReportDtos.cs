using System.Text.Json.Nodes;

namespace ReportsDashboard.Application.DTOs;

/// <summary>Reporte tal como lo ve el front: sin credenciales y con la próxima ejecución calculada.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Name">Nombre visible.</param>
/// <param name="Source">Origen: <c>sql</c>, <c>mongo</c> o <c>join</c>.</param>
/// <param name="SqlDatabase">Base SQL alternativa del mismo servidor, o <c>null</c>.</param>
/// <param name="Query">Consulta: T-SQL, especificación MongoDB o configuración del combinado (JSON).</param>
/// <param name="Cards">Indicadores por defecto del reporte (JSON del front).</param>
/// <param name="RefreshedAt">Fecha de la foto vigente (ISO 8601, UTC).</param>
/// <param name="RowCount">Filas de la foto vigente.</param>
/// <param name="QueryDurationMs">Duración de la consulta de origen.</param>
/// <param name="TotalDurationMs">Duración total, incluido el guardado de la foto.</param>
/// <param name="Schedule"><c>off</c>, un intervalo o <c>cron:</c> con cinco campos.</param>
/// <param name="ScheduleError">Último error de una ejecución programada.</param>
/// <param name="NextRunAt">Próxima ejecución programada (ISO 8601, UTC).</param>
public sealed record ReportDto(int Id, string Name, string Source, string? SqlDatabase, string Query, JsonNode? Cards, string? RefreshedAt,
    int RowCount, int? QueryDurationMs, int? TotalDurationMs, string Schedule, string? ScheduleError, string? NextRunAt);

/// <summary>Alta de un reporte vacío.</summary>
public sealed record CreateReportRequest(string? Name);

/// <summary>Cambios de un reporte. Los campos omitidos conservan su valor (salvo <c>SqlDatabase</c>, que vacío usa la base configurada).</summary>
public sealed record UpdateReportRequest(string? Name, string? Source, string? SqlDatabase, string? Query, JsonNode? Cards, string? Schedule);

/// <summary>Resultado de actualizar la foto de un reporte.</summary>
public sealed record ExecutionResultDto(int RowCount, string? RefreshedAt, long QueryDurationMs, long TotalDurationMs);

/// <summary>Página de filas de una foto o de una vista previa.</summary>
public sealed record PageDto(List<JsonObject> Rows, int Page, int PageSize, int Total);
