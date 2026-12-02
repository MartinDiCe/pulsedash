using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Application.Services;
using ReportsDashboard.Domain.Rules;

namespace ReportsDashboard.Infrastructure.Scheduling;

/// <summary>
/// Ejecuta los reportes programados. Revisa cada quince segundos; un reporte que ya se está ejecutando se saltea. El intento
/// se registra antes de ejecutar, así un error no provoca reintentos inmediatos, y el error queda visible en el reporte.
/// </summary>
public sealed class ReportScheduler(IServiceScopeFactory scopes, ExecutionRegistry registry, ISecretRedactor redactor, ILogger<ReportScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try { await RunDueReportsAsync(stoppingToken); }
            catch (Exception error) when (error is not OperationCanceledException) { logger.LogError(error, "Error al revisar los reportes programados"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunDueReportsAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var reports = scope.ServiceProvider.GetRequiredService<IReportRepository>();
        var execution = scope.ServiceProvider.GetRequiredService<ReportExecutionService>();
        foreach (var report in await reports.GetScheduledAsync(cancellationToken))
        {
            if (registry.IsRunning(report.Id)) continue;
            var now = DateTime.UtcNow;
            try
            {
                if (!ScheduleRules.IsDue(report, now)) continue;
                await reports.SetScheduleAttemptAsync(report.Id, now, cancellationToken);
                await execution.ExecuteAsync(report.Id, cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                var message = redactor.Redact(error.Message);
                await reports.SetScheduleErrorAsync(report.Id, message.Length > 500 ? message[..500] : message, cancellationToken);
                logger.LogWarning("Reporte programado {ReportId}: {Message}", report.Id, message);
            }
        }
    }
}
