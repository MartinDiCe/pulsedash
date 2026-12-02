using System.Collections.Concurrent;

namespace ReportsDashboard.Application.Services;

/// <summary>Reportes que se están ejecutando: evita dos actualizaciones simultáneas de la misma foto.</summary>
public sealed class ExecutionRegistry
{
    private readonly ConcurrentDictionary<int, byte> running = new();
    public bool TryStart(int reportId) => running.TryAdd(reportId, 0);
    public void Finish(int reportId) => running.TryRemove(reportId, out _);
    public bool IsRunning(int reportId) => running.ContainsKey(reportId);
}
