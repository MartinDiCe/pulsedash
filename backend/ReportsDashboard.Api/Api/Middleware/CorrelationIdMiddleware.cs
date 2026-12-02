namespace ReportsDashboard.Api.Middleware;

/// <summary>Asigna un identificador a cada pedido (o usa el de <c>X-Correlation-ID</c>) para cruzar la respuesta con los logs.</summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string Header = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var id = context.Request.Headers[Header].FirstOrDefault() is { Length: > 0 and <= 64 } incoming ? incoming : Guid.NewGuid().ToString("N")[..12];
        context.Items[ItemKey] = id;
        context.Response.Headers[Header] = id;
        using (Serilog.Context.LogContext.PushProperty("CorrelationId", id)) await next(context);
    }
}
