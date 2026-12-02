using System.Diagnostics;
using System.Reactive.Linq;
using System.Text.Json.Nodes;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Entities;
using ReportsDashboard.Domain.Exceptions;
using ReportsDashboard.Domain.Rules;

namespace ReportsDashboard.Application.Services;

/// <summary>Vistas previas: ejecutan una consulta sin guardar reporte ni foto, y calculan indicadores sin guardarlos.</summary>
public interface IPreviewService
{
    IObservable<PreviewDto> RunAsync(PreviewRequest request);
    IObservable<PageDto> GetRowsAsync(string token, int page);
    IObservable<JsonArray> SummaryAsync(SummaryPreviewRequest request);
}

public sealed class PreviewService(
    IServiceExecutor executor, ReportExecutionService execution, PreviewStore previews, IReportRepository reports,
    ISnapshotRepository snapshots, IConnectionState connections, ISecretRedactor redactor) : IPreviewService
{
    private const string Expired = "La vista previa venció. Ejecutala otra vez.";

    public IObservable<PreviewDto> RunAsync(PreviewRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var source = request.Source ?? ReportSources.Sql;
            if (!ReportSources.IsValid(source)) throw new DashboardValidationException("Origen de datos inválido");
            var database = source == ReportSources.Sql ? SqlNames.ValidDatabase(request.SqlDatabase) : null;
            var result = await execution.RunAsync(source, request.Query, database, null, ct);
            var token = previews.Add(result.Rows, source, database, result.Query, result.QueryDurationMs, watch.ElapsedMilliseconds);
            return new PreviewDto(token, result.Rows.Count, result.QueryDurationMs, watch.ElapsedMilliseconds, connections.Limits.PageSize, result.JoinInfo);
        }
        catch (Exception error) when (error is not ExecutionFailedException and not OperationCanceledException)
        {
            throw new ExecutionFailedException(redactor.Redact(error.Message), watch.ElapsedMilliseconds, error);
        }
    }));

    public IObservable<PageDto> GetRowsAsync(string token, int page) => executor.ExecuteAsync(() => Observable.Start(() =>
    {
        var preview = previews.Get(token) ?? throw new NotFoundException(Expired);
        page = Math.Max(page, 1);
        var size = connections.Limits.PageSize;
        return new PageDto(preview.Rows.Skip((page - 1) * size).Take(size).Select(r => (JsonObject)r.DeepClone()).ToList(), page, size, preview.Rows.Count);
    }));

    public IObservable<JsonArray> SummaryAsync(SummaryPreviewRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var cards = new JsonArray((request.Cards ?? []).Take(50).Select(c => c?.DeepClone()).ToArray());
        List<JsonObject> rows;
        if (!string.IsNullOrEmpty(request.Token)) rows = (previews.Get(request.Token) ?? throw new NotFoundException(Expired)).Rows;
        else
        {
            var report = request.ReportId is { } id ? await reports.GetAsync(id, ct) : null;
            if (report is null) throw new NotFoundException("Reporte inexistente");
            rows = await snapshots.AllAsync(report.Id, ct);
        }
        return CardEvaluator.Summarize(rows, cards);
    }));
}
