using Serilog;
using Serilog.Events;

namespace ReportsDashboard.Configuration;

/// <summary>
/// Serilog a consola con el identificador de cada pedido. El nivel se ajusta con <c>LOG_LEVEL</c> (por defecto Information);
/// el ruido de ASP.NET Core y EF Core queda en Warning.
/// </summary>
public static class LoggingConfigurator
{
    public static void Configure(WebApplicationBuilder builder)
    {
        var level = Enum.TryParse<LogEventLevel>(builder.Configuration["LOG_LEVEL"], true, out var parsed) ? parsed : LogEventLevel.Information;
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(level)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            .Enrich.FromLogContext()
            .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
        builder.Host.UseSerilog();
    }
}
