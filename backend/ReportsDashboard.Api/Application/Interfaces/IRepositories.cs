using System.Text.Json.Nodes;
using ReportsDashboard.Domain.Entities;

namespace ReportsDashboard.Application.Interfaces;

public interface IReportRepository
{
    Task<List<Report>> GetAllAsync(CancellationToken cancellationToken);
    Task<List<Report>> GetScheduledAsync(CancellationToken cancellationToken);
    Task<Report?> GetAsync(int id, CancellationToken cancellationToken);
    Task<Report> AddAsync(Report report, CancellationToken cancellationToken);
    Task UpdateAsync(Report report, CancellationToken cancellationToken);
    Task SetScheduleAttemptAsync(int id, DateTime attemptAt, CancellationToken cancellationToken);
    Task SetScheduleErrorAsync(int id, string? error, CancellationToken cancellationToken);
}

public interface IBoardRepository
{
    Task<List<Board>> GetAllAsync(CancellationToken cancellationToken);
    Task<Board?> GetAsync(int id, CancellationToken cancellationToken);
    Task<int> CountAsync(CancellationToken cancellationToken);
    Task<Board> AddAsync(string name, CancellationToken cancellationToken);
    Task RenameAsync(Board board, string name, CancellationToken cancellationToken);
    Task DeleteAsync(Board board, CancellationToken cancellationToken);
    Task<BoardReport?> GetLinkAsync(int boardId, int reportId, CancellationToken cancellationToken);
    Task AddLinkAsync(int boardId, int reportId, string cards, CancellationToken cancellationToken);
    Task UpdateLinkAsync(BoardReport link, CancellationToken cancellationToken);
    Task RemoveLinkAsync(int boardId, int reportId, CancellationToken cancellationToken);
}

/// <summary>Filas de la foto vigente de cada reporte.</summary>
public interface ISnapshotRepository
{
    /// <summary>Reemplaza la foto y actualiza los datos del reporte en una sola transacción.</summary>
    Task ReplaceAsync(Report report, IReadOnlyList<JsonObject> rows, CancellationToken cancellationToken);
    Task<List<JsonObject>> PageAsync(int reportId, int page, int pageSize, CancellationToken cancellationToken);
    Task<List<JsonObject>> AllAsync(int reportId, CancellationToken cancellationToken);
}
