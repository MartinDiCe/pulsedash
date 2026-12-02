using System.Reflection;
using Microsoft.OpenApi;

namespace ReportsDashboard.Configuration;

/// <summary>Documentación OpenAPI con los comentarios XML de controladores y DTOs. Se publica en <c>/swagger</c>.</summary>
public static class SwaggerConfig
{
    public static IServiceCollection AddSwaggerConfiguration(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "PulseDash API",
                Version = "v1",
                Description = "API del tablero de reportes: reportes SQL Server, MongoDB y combinados, fotos persistidas, tableros e " +
                              "indicadores. Las consultas corren con cuentas de solo lectura y las credenciales nunca salen del servidor.",
            });
            var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
            if (File.Exists(xml)) options.IncludeXmlComments(xml);
        });
        return services;
    }

    public static WebApplication UseSwaggerConfiguration(this WebApplication app)
    {
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "PulseDash API v1");
            options.DocumentTitle = "PulseDash API";
        });
        return app;
    }
}
