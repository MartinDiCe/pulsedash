using MongoDB.Driver;
using Microsoft.Data.SqlClient;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Api.Middleware;

/// <summary>
/// Captura toda excepción no controlada, la registra según su severidad y responde JSON con <c>message</c> (el texto que muestra
/// la pantalla), sin credenciales. Los errores de las bases consultadas son problemas del reporte (400), no del servicio.
/// </summary>
public sealed class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger, ISecretRedactor redactor)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { /* the browser left */ }
        catch (Exception error) { await HandleAsync(context, error); }
    }

    private async Task HandleAsync(HttpContext context, Exception error)
    {
        var (status, message) = Classify(error);
        message = redactor.Redact(message);
        var correlationId = context.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out var id) ? id : "-";
        if (status >= 500)
            logger.LogError(error, "[{Method}] {Path} → {Status}: {Message}", context.Request.Method, context.Request.Path, status, message);
        else
            logger.LogWarning("[{Method}] {Path} → {Status}: {Message}", context.Request.Method, context.Request.Path, status, message);
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = status;
        long? totalDurationMs = error is ExecutionFailedException failed ? failed.TotalDurationMs : null;
        await context.Response.WriteAsJsonAsync(new { message, totalDurationMs, path = context.Request.Path.Value, method = context.Request.Method, correlationId });
    }

    private static (int Status, string Message) Classify(Exception error) => error switch
    {
        NotFoundException => (404, error.Message),
        ConflictException => (409, error.Message),
        ExecutionFailedException or DashboardValidationException => (400, error.Message),
        SqlException sql => (400, sql.Number == -2 ? "La consulta superó el tiempo máximo de espera" : error.Message),
        MongoException or TimeoutException => (400, error.Message),
        BadHttpRequestException bad => (bad.StatusCode, "El pedido no es válido"),
        _ => (500, "Ocurrió un error inesperado. Revisá los logs del servicio con el correlationId."),
    };
}
