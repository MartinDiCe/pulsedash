using System.Diagnostics;
using System.Text.Json.Nodes;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Entities;
using ReportsDashboard.Domain.Exceptions;
using ReportsDashboard.Domain.Rules;

namespace ReportsDashboard.Application.Services;

/// <summary>Resultado de ejecutar la consulta de un reporte (todavía sin guardar).</summary>
public sealed record QueryResult(string Query, List<JsonObject> Rows, long QueryDurationMs, JoinInfo? JoinInfo);

/// <summary>
/// Ejecuta consultas de los tres orígenes y actualiza fotos. Los combinados leen sus dos lados (una consulta propia o la foto
/// de un reporte, actualizada antes si así se configuró) y los unen en memoria.
/// </summary>
public sealed class ReportExecutionService(
    IConnectionState connections, ISqlQuerySource sql, IMongoQuerySource mongo, IReportRepository reports,
    ISnapshotRepository snapshots, ExecutionRegistry registry, ISecretRedactor redactor)
{
    /// <summary>Valida la consulta y devuelve su texto normalizado, el que se compara entre la vista previa y el reporte.</summary>
    public async Task<string> NormalizeAsync(string source, string? text, int? selfId, CancellationToken cancellationToken) => source switch
    {
        ReportSources.Join => (await ResolveJoinAsync(text, selfId, cancellationToken)).Spec.ToText(),
        ReportSources.Mongo => mongo.Validate(text),
        _ => SqlReadOnlyGuard.Validate(text),
    };

    public async Task<QueryResult> RunAsync(string source, string? text, string? sqlDatabase, int? selfId, CancellationToken cancellationToken)
    {
        var maxRows = connections.Limits.MaxRows;
        if (source == ReportSources.Join) return await RunJoinAsync(text, selfId, cancellationToken);
        if (source == ReportSources.Mongo)
        {
            if (!connections.MongoReady) throw new DashboardValidationException(connections.MongoProblem);
            var query = mongo.Validate(text);
            var result = await mongo.RunAsync(query, cancellationToken);
            if (result.Rows.Count > maxRows) throw new DashboardValidationException($"La consulta superó el límite de {maxRows} filas. Agregá un filtro o un $limit.");
            return new QueryResult(query, redactor.RedactRows(result.Rows), result.QueryDurationMs, null);
        }
        if (!connections.SqlReady) throw new DashboardValidationException(connections.SqlProblem);
        var sqlText = SqlReadOnlyGuard.Validate(text);
        var sqlResult = await sql.RunAsync(sqlText, SqlNames.ValidDatabase(sqlDatabase), cancellationToken);
        if (sqlResult.Rows.Count > maxRows) throw new DashboardValidationException($"La consulta superó el límite de {maxRows} filas. Agregá un filtro en SQL.");
        return new QueryResult(sqlText, redactor.RedactRows(sqlResult.Rows), sqlResult.QueryDurationMs, null);
    }

    /// <summary>Ejecuta el reporte y reemplaza su foto. Falla si ya se está ejecutando.</summary>
    public async Task<(Report Report, long QueryDurationMs, long TotalDurationMs)> ExecuteAsync(int reportId, CancellationToken cancellationToken)
    {
        var report = await reports.GetAsync(reportId, cancellationToken) ?? throw new NotFoundException("Reporte inexistente");
        if (!registry.TryStart(report.Id)) throw new ConflictException("El reporte ya está en ejecución");
        var watch = Stopwatch.StartNew();
        try
        {
            var result = await RunAsync(report.Source, report.Query, report.SqlDatabase, report.Id, cancellationToken);
            report.RefreshedAt = DateTime.UtcNow;
            report.RowTotal = result.Rows.Count;
            report.QueryDurationMs = (int)result.QueryDurationMs;
            report.TotalDurationMs = (int)watch.ElapsedMilliseconds;
            report.ScheduleError = null;
            await snapshots.ReplaceAsync(report, result.Rows, cancellationToken);
            return (report, result.QueryDurationMs, report.TotalDurationMs.Value);
        }
        catch (Exception error) when (error is not ExecutionFailedException)
        {
            throw new ExecutionFailedException(redactor.Redact(error.Message), watch.ElapsedMilliseconds, error);
        }
        finally { registry.Finish(report.Id); }
    }

    private sealed record ResolvedSide(JoinSide Side, Report? Report);

    private async Task<(JoinSpec Spec, ResolvedSide Base, ResolvedSide Lookup)> ResolveJoinAsync(string? text, int? selfId, CancellationToken cancellationToken)
    {
        var spec = JoinSpec.Parse(text);
        return (spec, await ResolveSideAsync(spec.Base, "base", selfId, cancellationToken), await ResolveSideAsync(spec.Lookup, "lookup", selfId, cancellationToken));
    }

    private async Task<ResolvedSide> ResolveSideAsync(JoinSide side, string which, int? selfId, CancellationToken cancellationToken)
    {
        if (!side.IsReport)
        {
            try
            {
                if (side.Source == ReportSources.Mongo) mongo.Validate(side.Query); else SqlReadOnlyGuard.Validate(side.Query);
            }
            catch (DashboardValidationException e) { throw new DashboardValidationException($"Consulta {JoinSpec.SideOf[which]}: {e.Message}"); }
            return new ResolvedSide(side, null);
        }
        var report = side.ReportId is { } id ? await reports.GetAsync(id, cancellationToken) : null;
        if (report is null) throw new DashboardValidationException($"Elegí el reporte {JoinSpec.SideOf[which]}");
        if (selfId == report.Id) throw new DashboardValidationException("Un reporte combinado no puede usarse a sí mismo");
        if (report.Source == ReportSources.Join) throw new DashboardValidationException("Por ahora se combinan reportes SQL o MongoDB, no otros combinados");
        return new ResolvedSide(side, report);
    }

    private async Task<QueryResult> RunJoinAsync(string? text, int? selfId, CancellationToken cancellationToken)
    {
        var (spec, baseSide, lookupSide) = await ResolveJoinAsync(text, selfId, cancellationToken);
        var watch = Stopwatch.StartNew();
        // Sides run one after the other: both may read and write the snapshot store through the same unit of work.
        var baseRows = await SideRowsAsync(baseSide, spec.Refresh, "base", cancellationToken);
        var lookupRows = await SideRowsAsync(lookupSide, spec.Refresh, "lookup", cancellationToken);
        var (rows, info) = JoinEngine.Combine(spec, baseRows, lookupRows, connections.Limits.MaxRows);
        return new QueryResult(spec.ToText(), rows, watch.ElapsedMilliseconds, info);
    }

    // A query side runs now. A report side is refreshed first when asked (skipped if it is already running) and its snapshot is used.
    private async Task<List<JsonObject>> SideRowsAsync(ResolvedSide resolved, bool refresh, string which, CancellationToken cancellationToken)
    {
        if (resolved.Report is null)
        {
            try { return (await RunAsync(resolved.Side.Source, resolved.Side.Query, resolved.Side.SqlDatabase, null, cancellationToken)).Rows; }
            catch (DashboardValidationException e) { throw new DashboardValidationException($"Consulta {JoinSpec.SideOf[which]}: {e.Message}"); }
            catch (Exception e) when (e is not OperationCanceledException) { throw new DashboardValidationException($"Consulta {JoinSpec.SideOf[which]}: {redactor.Redact(e.Message)}", e); }
        }
        if (refresh && !registry.IsRunning(resolved.Report.Id))
        {
            try { await ExecuteAsync(resolved.Report.Id, cancellationToken); }
            catch (ExecutionFailedException e) { throw new DashboardValidationException($"Reporte \"{resolved.Report.Name}\": {e.Message}", e); }
        }
        return await snapshots.AllAsync(resolved.Report.Id, cancellationToken);
    }
}
