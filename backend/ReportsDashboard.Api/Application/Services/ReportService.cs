using System.Reactive.Linq;
using System.Text.Json.Nodes;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Entities;
using ReportsDashboard.Domain.Exceptions;
using ReportsDashboard.Domain.Rules;

namespace ReportsDashboard.Application.Services;

/// <summary>Alta, edición y ejecución de reportes, y lectura de sus fotos e indicadores.</summary>
public interface IReportService
{
    IObservable<List<ReportDto>> GetAllAsync();
    IObservable<ReportDto> CreateAsync(CreateReportRequest request);
    IObservable<ReportDto> UpdateAsync(int id, UpdateReportRequest request);
    IObservable<ExecutionResultDto> ExecuteAsync(int id);
    IObservable<PageDto> GetRowsAsync(int id, int page);
    IObservable<JsonArray> GetSummaryAsync(int id, int? boardId);
    IObservable<ReportDto> CommitPreviewAsync(int id, CommitPreviewRequest request);
}

public sealed class ReportService(
    IServiceExecutor executor, IReportRepository reports, IBoardRepository boards, ISnapshotRepository snapshots,
    ReportExecutionService execution, PreviewStore previews, IConnectionState connections) : IReportService
{
    public IObservable<List<ReportDto>> GetAllAsync() => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
        (await reports.GetAllAsync(ct)).Select(ToDto).ToList()));

    public IObservable<ReportDto> CreateAsync(CreateReportRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var name = Truncate(string.IsNullOrEmpty(request.Name) ? "Nuevo reporte" : request.Name, 120);
        return ToDto(await reports.AddAsync(new Report { Name = name }, ct));
    }));

    public IObservable<ReportDto> UpdateAsync(int id, UpdateReportRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var report = await reports.GetAsync(id, ct) ?? throw new NotFoundException("Reporte inexistente");
        var source = request.Source ?? report.Source;
        if (!ReportSources.IsValid(source)) throw new DashboardValidationException("Origen de datos inválido");
        report.Name = Truncate(request.Name ?? report.Name, 120);
        report.Source = source;
        report.SqlDatabase = SqlNames.ValidDatabase(request.SqlDatabase);
        report.Query = request.Query ?? report.Query;
        if (request.Cards is JsonArray cards) report.Cards = cards.ToJsonString();
        report.Schedule = ScheduleRules.Validate(request.Schedule ?? report.Schedule);
        report.ScheduleError = null;
        await reports.UpdateAsync(report, ct);
        return ToDto(report);
    }));

    public IObservable<ExecutionResultDto> ExecuteAsync(int id) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var (report, queryMs, totalMs) = await execution.ExecuteAsync(id, ct);
        return new ExecutionResultDto(report.RowTotal, Iso(report.RefreshedAt), queryMs, totalMs);
    }));

    public IObservable<PageDto> GetRowsAsync(int id, int page) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var report = await reports.GetAsync(id, ct) ?? throw new NotFoundException("Reporte inexistente");
        var size = connections.Limits.PageSize;
        page = Math.Max(page, 1);
        return new PageDto(await snapshots.PageAsync(report.Id, page, size, ct), page, size, report.RowTotal);
    }));

    public IObservable<JsonArray> GetSummaryAsync(int id, int? boardId) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var report = await reports.GetAsync(id, ct) ?? throw new NotFoundException("Reporte inexistente");
        var cards = report.Cards;
        if (boardId is { } board)
            cards = (await boards.GetLinkAsync(board, report.Id, ct) ?? throw new NotFoundException("El reporte no está en ese tablero")).Cards;
        return CardEvaluator.Summarize(await snapshots.AllAsync(report.Id, ct), ParseCards(cards));
    }));

    public IObservable<ReportDto> CommitPreviewAsync(int id, CommitPreviewRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var report = await reports.GetAsync(id, ct) ?? throw new NotFoundException("Reporte inexistente");
        var preview = previews.Get(request.Token) ?? throw new DashboardValidationException("La vista previa venció. Ejecutala otra vez.");
        var query = await execution.NormalizeAsync(report.Source, report.Query, report.Id, ct);
        if (report.Source != preview.Source || report.SqlDatabase != preview.SqlDatabase || query != preview.Query)
            throw new DashboardValidationException("La consulta cambió desde la vista previa.");
        report.RefreshedAt = DateTime.UtcNow;
        report.RowTotal = preview.Rows.Count;
        report.QueryDurationMs = (int)preview.QueryDurationMs;
        report.TotalDurationMs = (int)preview.TotalDurationMs;
        await snapshots.ReplaceAsync(report, preview.Rows, ct);
        previews.Remove(request.Token!);
        return ToDto(report);
    }));

    internal static ReportDto ToDto(Report r)
    {
        string? nextRun = null;
        try { nextRun = Iso(ScheduleRules.NextRun(r, DateTime.UtcNow)); } catch (Exception) { /* an invalid stored schedule shows no next run */ }
        return new ReportDto(r.Id, r.Name, r.Source, r.SqlDatabase, r.Query, ParseCards(r.Cards), Iso(r.RefreshedAt), r.RowTotal,
            r.QueryDurationMs, r.TotalDurationMs, r.Schedule, r.ScheduleError, nextRun);
    }

    internal static JsonArray ParseCards(string? json)
    {
        try { return JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json) as JsonArray ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }

    internal static string? Iso(DateTime? value) => value is { } v ? RowValues.Iso(v) : null;

    private static string Truncate(string value, int max) => value.Length > max ? value[..max] : value;
}
