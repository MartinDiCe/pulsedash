using ReportsDashboard.Api.Middleware;
using ReportsDashboard.Configuration;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
LoggingConfigurator.Configure(builder);

builder.Services.AddDashboard(builder.Configuration);
builder.Services.AddSwaggerConfiguration();
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1024 * 1024);

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging(options => options.GetLevel = (context, _, error) =>
    error is not null || context.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
    : context.Request.Path.StartsWithSegments("/api") ? Serilog.Events.LogEventLevel.Information : Serilog.Events.LogEventLevel.Debug);
app.UseMiddleware<ExceptionMiddleware>();
app.UseBrandingFiles();
app.UseRouting();
app.UseSwaggerConfiguration();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "UP" })).ExcludeFromDescription();

try { app.Run(); }
finally { Log.CloseAndFlush(); }
