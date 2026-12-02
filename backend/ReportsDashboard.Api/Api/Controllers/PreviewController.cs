using System.Reactive.Linq;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Services;

namespace ReportsDashboard.Api.Controllers;

/// <summary>Vistas previas: consultas e indicadores sin guardar.</summary>
[ApiController]
[Route("api")]
[Produces("application/json")]
public sealed class PreviewController(IPreviewService service) : ControllerBase
{
    /// <summary>Ejecuta una consulta sin guardar reporte ni foto. Devuelve un token válido por diez minutos.</summary>
    [HttpPost("preview")]
    [ProducesResponseType<PreviewDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RunAsync([FromBody] PreviewRequest request) => Ok(await service.RunAsync(request).FirstAsync());

    /// <summary>Una página de filas de una vista previa.</summary>
    [HttpGet("preview/{token}/rows")]
    [ProducesResponseType<PageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRowsAsync(string token, [FromQuery] int page = 1) => Ok(await service.GetRowsAsync(token, page).FirstAsync());

    /// <summary>Indicadores calculados sin guardarlos, sobre una vista previa o sobre la foto de un reporte.</summary>
    [HttpPost("summary-preview")]
    [ProducesResponseType<JsonArray>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SummaryAsync([FromBody] SummaryPreviewRequest request) => Ok(await service.SummaryAsync(request).FirstAsync());
}
