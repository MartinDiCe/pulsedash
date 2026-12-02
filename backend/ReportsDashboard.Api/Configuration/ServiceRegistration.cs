using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Application.Services;
using ReportsDashboard.Infrastructure.Connections;
using ReportsDashboard.Infrastructure.DataSources;
using ReportsDashboard.Infrastructure.Persistence;
using ReportsDashboard.Infrastructure.Repositories;
using ReportsDashboard.Infrastructure.Scheduling;

namespace ReportsDashboard.Configuration;

/// <summary>Registro de dependencias por capa.</summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddDashboard(this IServiceCollection services, IConfiguration configuration)
    {
        // Persistence: the dashboard's own store (SQL Server, write account).
        services.AddDbContext<DashboardDbContext>(options => options.UseSqlServer(DatabaseInitializer.StoreConnectionString(configuration),
            sql => sql.EnableRetryOnFailure(3).CommandTimeout(120)));
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IBoardRepository, BoardRepository>();
        services.AddScoped<ISnapshotRepository, SnapshotRepository>();
        services.AddSingleton<DatabaseInitializer>();

        // Data sources the reports read from (read-only accounts).
        services.AddSingleton<ConnectionState>();
        services.AddSingleton<IConnectionState>(sp => sp.GetRequiredService<ConnectionState>());
        services.AddSingleton<ISecretRedactor, SecretRedactor>();
        services.AddSingleton<SqlConnectionFactory>();
        services.AddSingleton<ISqlQuerySource, SqlServerQuerySource>();
        services.AddSingleton<MongoQuerySource>();
        services.AddSingleton<IMongoQuerySource>(sp => sp.GetRequiredService<MongoQuerySource>());
        services.AddSingleton<ConnectionBootstrapper>();

        // Application services (reactive).
        services.AddSingleton<IServiceExecutor, ReactiveServiceExecutor>();
        services.AddSingleton<ExecutionRegistry>();
        services.AddSingleton<PreviewStore>();
        services.AddScoped<ReportExecutionService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IBoardService, BoardService>();
        services.AddScoped<IPreviewService, PreviewService>();
        services.AddScoped<ISystemService, SystemService>();

        services.AddHostedService<StartupInitializer>();
        services.AddHostedService<ReportScheduler>();

        services.AddControllers()
            .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context =>
                new BadRequestObjectResult(new { message = "El pedido no es válido: " + string.Join("; ", context.ModelState
                    .Where(e => e.Value?.Errors.Count > 0).Select(e => e.Key)) }));
        return services;
    }
}

/// <summary>
/// Antes de aceptar pedidos: prepara el almacén y resuelve las conexiones de los reportes. Corre antes de que el servidor web
/// empiece a escuchar.
/// </summary>
public sealed class StartupInitializer(DatabaseInitializer store, ConnectionBootstrapper connections) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await store.InitializeAsync(cancellationToken);
        await connections.InitializeAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
