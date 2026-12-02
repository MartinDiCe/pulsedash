using Cronos;
using ReportsDashboard.Domain.Entities;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Domain.Rules;

/// <summary>Programación de un reporte: intervalos fijos o cron de cinco campos en horario de Buenos Aires.</summary>
public static class ScheduleRules
{
    public static readonly IReadOnlyDictionary<string, int> IntervalMinutes = new Dictionary<string, int>
    {
        ["2m"] = 2, ["5m"] = 5, ["10m"] = 10, ["15m"] = 15, ["30m"] = 30, ["1h"] = 60, ["2h"] = 120, ["4h"] = 240,
    };

    public static readonly TimeZoneInfo BuenosAires = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    public static string Validate(string? value)
    {
        var schedule = (value ?? "off").Trim();
        if (schedule == "off" || IntervalMinutes.ContainsKey(schedule)) return schedule;
        if (!schedule.StartsWith("cron:", StringComparison.Ordinal)) throw new DashboardValidationException("Frecuencia inválida");
        var expression = schedule[5..].Trim();
        if (expression.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length != 5)
            throw new DashboardValidationException("El cron debe tener 5 campos: minuto hora día mes día-semana");
        try { CronExpression.Parse(expression); }
        catch (CronFormatException e) { throw new DashboardValidationException($"Cron inválido: {e.Message}"); }
        return schedule;
    }

    /// <summary>Próxima ejecución prevista (UTC), o <c>null</c> si no está programado.</summary>
    public static DateTime? NextRun(Report report, DateTime nowUtc)
    {
        if (report.Schedule == "off") return null;
        if (report.Schedule.StartsWith("cron:", StringComparison.Ordinal))
            return CronExpression.Parse(report.Schedule[5..].Trim()).GetNextOccurrence(nowUtc, BuenosAires);
        if (!IntervalMinutes.TryGetValue(report.Schedule, out var minutes)) return null;
        var last = new[] { report.RefreshedAt ?? DateTime.MinValue, report.ScheduleAttemptAt ?? DateTime.MinValue }.Max();
        var due = last == DateTime.MinValue ? nowUtc : last.AddMinutes(minutes);
        return due > nowUtc ? due : nowUtc;
    }

    /// <summary>
    /// Si corresponde ejecutarlo ahora. Cron: hubo una ocurrencia posterior al último intento. Intervalo: pasó el intervalo
    /// desde el último intento. Sin intentos previos, se ejecuta.
    /// </summary>
    public static bool IsDue(Report report, DateTime nowUtc)
    {
        if (report.Schedule == "off") return false;
        if (report.ScheduleAttemptAt is not { } attempt) return true;
        attempt = DateTime.SpecifyKind(attempt, DateTimeKind.Utc);
        if (report.Schedule.StartsWith("cron:", StringComparison.Ordinal))
        {
            var next = CronExpression.Parse(report.Schedule[5..].Trim()).GetNextOccurrence(attempt, BuenosAires);
            return next is not null && next <= nowUtc;
        }
        return IntervalMinutes.TryGetValue(report.Schedule, out var minutes) && nowUtc - attempt >= TimeSpan.FromMinutes(minutes);
    }
}
