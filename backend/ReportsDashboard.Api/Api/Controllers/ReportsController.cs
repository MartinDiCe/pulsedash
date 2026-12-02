using System.Reactive.Linq;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Services;

namespace ReportsDashboard.Api.Controllers;

/// <summary>Reportes: alta, edición, ejecución, filas de la foto e indicadores.</summary>
[ApiController]
[Route("api/reports")]
[Produces("application/json")]
public sealed class ReportsController(IReportService service) : ControllerBase
{
    /// <summary>Todos los reportes, del más nuevo al más viejo.</summary>
    [HttpGet]
    [ProducesResponseType<List<ReportDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllAsync() => Ok(await service.GetAllAsync().FirstAsync());

    /// <summary>Crea un reporte vacío (sin consulta ni foto).</summary>
    [HttpPost]
    [ProducesResponseType<ReportDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAsync([FromBody] CreateReportRequest request) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request).FirstAsync());

    /// <summary>Guarda nombre, origen, consulta, indicadores por defecto y programación.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<ReportDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAsync(int id, [FromBody] UpdateReportRequest request) => Ok(await service.UpdateAsync(id, request).FirstAsync());

    /// <summary>Ejecuta la consulta y reemplaza la foto vigente.</summary>
    [HttpPost("{id:int}/execute")]
    [ProducesResponseType<ExecutionResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExecuteAsync(int id) => Ok(await service.ExecuteAsync(id).FirstAsync());

    /// <summary>Una página de filas de la foto vigente.</summary>
    [HttpGet("{id:int}/rows")]
    [ProducesResponseType<PageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRowsAsync(int id, [FromQuery] int page = 1) => Ok(await service.GetRowsAsync(id, page).FirstAsync());

    /// <summary>Indicadores calculados sobre la foto: los del tablero indicado o, sin tablero, los del reporte.</summary>
    [HttpGet("{id:int}/summary")]
    [ProducesResponseType<JsonArray>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSummaryAsync(int id, [FromQuery] int? boardId) => Ok(await service.GetSummaryAsync(id, boardId).FirstAsync());

    /// <summary>Convierte una vista previa en la foto del reporte, sin volver a consultar el origen.</summary>
    [HttpPost("{id:int}/commit-preview")]
    [ProducesResponseType<ReportDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CommitPreviewAsync(int id, [FromBody] CommitPreviewRequest request) => Ok(await service.CommitPreviewAsync(id, request).FirstAsync());
}
