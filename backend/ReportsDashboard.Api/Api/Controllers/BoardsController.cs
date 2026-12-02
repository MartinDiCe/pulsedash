using System.Reactive.Linq;
using Microsoft.AspNetCore.Mvc;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Services;

namespace ReportsDashboard.Api.Controllers;

/// <summary>Tableros (solapas) y la ubicación de los reportes en cada uno.</summary>
[ApiController]
[Route("api/boards")]
[Produces("application/json")]
public sealed class BoardsController(IBoardService service) : ControllerBase
{
    /// <summary>Todos los tableros con sus reportes.</summary>
    [HttpGet]
    [ProducesResponseType<List<BoardDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllAsync() => Ok(await service.GetAllAsync().FirstAsync());

    /// <summary>Crea un tablero vacío.</summary>
    [HttpPost]
    [ProducesResponseType<BoardDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAsync([FromBody] BoardNameRequest request) =>
        StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request).FirstAsync());

    /// <summary>Cambia el nombre de un tablero.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<BoardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RenameAsync(int id, [FromBody] BoardNameRequest request) => Ok(await service.RenameAsync(id, request).FirstAsync());

    /// <summary>Borra un tablero. Los reportes se conservan; debe quedar al menos un tablero.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteAsync(int id)
    {
        await service.DeleteAsync(id).FirstAsync();
        return NoContent();
    }

    /// <summary>Agrega un reporte existente al final del tablero.</summary>
    [HttpPost("{id:int}/reports")]
    [ProducesResponseType<BoardDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddReportAsync(int id, [FromBody] AddBoardReportRequest request) =>
        StatusCode(StatusCodes.Status201Created, await service.AddReportAsync(id, request).FirstAsync());

    /// <summary>Cambia los indicadores o la posición de un reporte en el tablero.</summary>
    [HttpPut("{id:int}/reports/{reportId:int}")]
    [ProducesResponseType<BoardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateReportAsync(int id, int reportId, [FromBody] UpdateBoardReportRequest request) =>
        Ok(await service.UpdateReportAsync(id, reportId, request).FirstAsync());

    /// <summary>Quita el reporte del tablero (el reporte no se borra).</summary>
    [HttpDelete("{id:int}/reports/{reportId:int}")]
    [ProducesResponseType<BoardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveReportAsync(int id, int reportId) => Ok(await service.RemoveReportAsync(id, reportId).FirstAsync());
}
