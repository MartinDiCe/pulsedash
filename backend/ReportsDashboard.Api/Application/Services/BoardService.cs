using System.Reactive.Linq;
using System.Text.Json.Nodes;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Entities;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Application.Services;

/// <summary>Tableros (solapas) y la ubicación de cada reporte en ellos.</summary>
public interface IBoardService
{
    IObservable<List<BoardDto>> GetAllAsync();
    IObservable<BoardDto> CreateAsync(BoardNameRequest request);
    IObservable<BoardDto> RenameAsync(int id, BoardNameRequest request);
    IObservable<bool> DeleteAsync(int id);
    IObservable<BoardDto> AddReportAsync(int id, AddBoardReportRequest request);
    IObservable<BoardDto> UpdateReportAsync(int id, int reportId, UpdateBoardReportRequest request);
    IObservable<BoardDto> RemoveReportAsync(int id, int reportId);
}

public sealed class BoardService(IServiceExecutor executor, IBoardRepository boards, IReportRepository reports) : IBoardService
{
    public IObservable<List<BoardDto>> GetAllAsync() => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
        (await boards.GetAllAsync(ct)).Select(ToDto).ToList()));

    public IObservable<BoardDto> CreateAsync(BoardNameRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
        ToDto(await boards.AddAsync(ValidName(request.Name ?? "Nuevo tablero"), ct))));

    public IObservable<BoardDto> RenameAsync(int id, BoardNameRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var board = await Find(id, ct);
        await boards.RenameAsync(board, ValidName(request.Name), ct);
        return ToDto(board);
    }));

    public IObservable<bool> DeleteAsync(int id) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var board = await Find(id, ct);
        if (await boards.CountAsync(ct) <= 1) throw new DashboardValidationException("Debe quedar al menos un tablero");
        await boards.DeleteAsync(board, ct);
        return true;
    }));

    public IObservable<BoardDto> AddReportAsync(int id, AddBoardReportRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var board = await Find(id, ct);
        _ = await reports.GetAsync(request.ReportId, ct) ?? throw new NotFoundException("Reporte inexistente");
        if (await boards.GetLinkAsync(board.Id, request.ReportId, ct) is not null) throw new ConflictException("El reporte ya está en este tablero");
        await boards.AddLinkAsync(board.Id, request.ReportId, (request.Cards as JsonArray ?? []).ToJsonString(), ct);
        return ToDto(await Find(id, ct));
    }));

    public IObservable<BoardDto> UpdateReportAsync(int id, int reportId, UpdateBoardReportRequest request) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var board = await Find(id, ct);
        var link = await boards.GetLinkAsync(board.Id, reportId, ct) ?? throw new NotFoundException("El reporte no está en este tablero");
        if (request.Cards is JsonArray cards) link.Cards = cards.ToJsonString();
        if (request.Position is { } position) link.Position = position;
        await boards.UpdateLinkAsync(link, ct);
        return ToDto(await Find(id, ct));
    }));

    public IObservable<BoardDto> RemoveReportAsync(int id, int reportId) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        var board = await Find(id, ct);
        await boards.RemoveLinkAsync(board.Id, reportId, ct);
        return ToDto(await Find(id, ct));
    }));

    private async Task<Board> Find(int id, CancellationToken ct) => await boards.GetAsync(id, ct) ?? throw new NotFoundException("Tablero inexistente");

    private static string ValidName(string? name)
    {
        var value = (name ?? "").Trim();
        if (value.Length > 120) value = value[..120];
        if (value.Length == 0) throw new DashboardValidationException("El tablero necesita un nombre");
        return value;
    }

    internal static BoardDto ToDto(Board board) => new(board.Id, board.Name,
        board.Reports.OrderBy(r => r.Position).ThenBy(r => r.ReportId)
            .Select(r => new BoardReportDto(r.ReportId, r.Position, ReportService.ParseCards(r.Cards))).ToList());
}
