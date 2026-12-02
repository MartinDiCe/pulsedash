using System.Reactive.Linq;
using Microsoft.AspNetCore.Mvc;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Services;

namespace ReportsDashboard.Api.Controllers;

/// <summary>Configuración visible, marca blanca y sugerencias del editor.</summary>
[ApiController]
[Route("api")]
[Produces("application/json")]
public sealed class SystemController(ISystemService service) : ControllerBase
{
    /// <summary>Límites, bases activas, estado de las conexiones y avisos de seguridad. Nunca incluye credenciales.</summary>
    [HttpGet("config")]
    [ProducesResponseType<ConfigDto>(StatusCodes.Status200OK)]
    public IActionResult GetConfig() => Ok(service.GetConfig());

    /// <summary>Nombre, logos y colores de esta instalación (marca blanca).</summary>
    [HttpGet("branding")]
    [ProducesResponseType<BrandingDto>(StatusCodes.Status200OK)]
    public IActionResult GetBranding()
    {
        Response.Headers.CacheControl = "no-cache";
        return Ok(service.GetBranding());
    }

    /// <summary>Bases SQL que la cuenta de reportes puede abrir.</summary>
    [HttpGet("sql/databases")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SqlDatabasesAsync() => Ok(await service.SqlDatabasesAsync().FirstAsync());

    /// <summary>Bases MongoDB visibles para el usuario (sin las internas).</summary>
    [HttpGet("mongo/databases")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MongoDatabasesAsync() => Ok(await service.MongoDatabasesAsync().FirstAsync());

    /// <summary>Colecciones de la base indicada o de la configurada (sin las del sistema).</summary>
    [HttpGet("mongo/collections")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MongoCollectionsAsync([FromQuery] string? database) => Ok(await service.MongoCollectionsAsync(database).FirstAsync());
}
