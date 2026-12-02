using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace ReportsDashboard.Application.Services;

/// <summary>Vista previa sin guardar: filas, consulta normalizada y tiempos.</summary>
public sealed record Preview(List<JsonObject> Rows, string Source, string? SqlDatabase, string Query, long QueryDurationMs, long TotalDurationMs, DateTime ExpiresAt);

/// <summary>Vistas previas en memoria: vencen a los diez minutos y se conservan como máximo veinte.</summary>
public sealed class PreviewStore
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const int Capacity = 20;
    private readonly ConcurrentDictionary<string, Preview> previews = new();

    public string Add(List<JsonObject> rows, string source, string? sqlDatabase, string query, long queryDurationMs, long totalDurationMs)
    {
        var now = DateTime.UtcNow;
        foreach (var (key, preview) in previews) if (preview.ExpiresAt < now) previews.TryRemove(key, out _);
        while (previews.Count >= Capacity)
        {
            var oldest = previews.MinBy(p => p.Value.ExpiresAt).Key;
            previews.TryRemove(oldest, out _);
        }
        var token = Guid.NewGuid().ToString();
        previews[token] = new Preview(rows, source, sqlDatabase, query, queryDurationMs, totalDurationMs, now + Lifetime);
        return token;
    }

    public Preview? Get(string? token) =>
        token is not null && previews.TryGetValue(token, out var preview) && preview.ExpiresAt >= DateTime.UtcNow ? preview : null;

    public void Remove(string token) => previews.TryRemove(token, out _);
}
