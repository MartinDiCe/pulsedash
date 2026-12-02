namespace ReportsDashboard.Domain.Exceptions;

/// <summary>Datos o configuración inválidos: el mensaje se muestra tal cual al usuario (HTTP 400).</summary>
public class DashboardValidationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>El recurso pedido no existe (HTTP 404).</summary>
public class NotFoundException(string message) : Exception(message);

/// <summary>La operación choca con el estado actual (HTTP 409).</summary>
public class ConflictException(string message) : Exception(message);

/// <summary>
/// Una ejecución que falló: conserva cuánto tardó, que la pantalla muestra junto al error.
/// </summary>
public class ExecutionFailedException(string message, long totalDurationMs, Exception? inner = null) : Exception(message, inner)
{
    public long TotalDurationMs { get; } = totalDurationMs;
}
