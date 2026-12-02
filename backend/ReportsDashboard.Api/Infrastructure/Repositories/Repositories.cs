using System.Data;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Entities;
using ReportsDashboard.Infrastructure.Persistence;

namespace ReportsDashboard.Infrastructure.Repositories;

public sealed class ReportRepository(DashboardDbContext db) : IReportRepository
{
    public Task<List<Report>> GetAllAsync(CancellationToken cancellationToken) =>
        db.Reports.AsNoTracking().OrderByDescending(r => r.Id).ToListAsync(cancellationToken);

    public Task<List<Report>> GetScheduledAsync(CancellationToken cancellationToken) =>
        db.Reports.AsNoTracking().Where(r => r.Schedule != "off").ToListAsync(cancellationToken);

    public Task<Report?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.Reports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<Report> AddAsync(Report report, CancellationToken cancellationToken)
    {
        db.Reports.Add(report);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(report).State = EntityState.Detached;
        return report;
    }

    public async Task UpdateAsync(Report report, CancellationToken cancellationToken)
    {
        db.Reports.Update(report);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(report).State = EntityState.Detached;
    }

    public Task SetScheduleAttemptAsync(int id, DateTime attemptAt, CancellationToken cancellationToken) =>
        db.Reports.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ScheduleAttemptAt, attemptAt), cancellationToken);

    public Task SetScheduleErrorAsync(int id, string? error, CancellationToken cancellationToken) =>
        db.Reports.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ScheduleError, error), cancellationToken);
}

public sealed class BoardRepository(DashboardDbContext db) : IBoardRepository
{
    public Task<List<Board>> GetAllAsync(CancellationToken cancellationToken) =>
        db.Boards.AsNoTracking().Include(b => b.Reports).OrderBy(b => b.Id).ToListAsync(cancellationToken);

    public Task<Board?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.Boards.AsNoTracking().Include(b => b.Reports).FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken) => db.Boards.CountAsync(cancellationToken);

    public async Task<Board> AddAsync(string name, CancellationToken cancellationToken)
    {
        var board = new Board { Name = name };
        db.Boards.Add(board);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(board).State = EntityState.Detached;
        return board;
    }

    public async Task RenameAsync(Board board, string name, CancellationToken cancellationToken)
    {
        await db.Boards.Where(b => b.Id == board.Id).ExecuteUpdateAsync(s => s.SetProperty(b => b.Name, name), cancellationToken);
        board.Name = name;
    }

    public Task DeleteAsync(Board board, CancellationToken cancellationToken) =>
        db.Boards.Where(b => b.Id == board.Id).ExecuteDeleteAsync(cancellationToken);

    public Task<BoardReport?> GetLinkAsync(int boardId, int reportId, CancellationToken cancellationToken) =>
        db.BoardReports.AsNoTracking().FirstOrDefaultAsync(l => l.BoardId == boardId && l.ReportId == reportId, cancellationToken);

    public async Task AddLinkAsync(int boardId, int reportId, string cards, CancellationToken cancellationToken)
    {
        var position = (await db.BoardReports.Where(l => l.BoardId == boardId).MaxAsync(l => (int?)l.Position, cancellationToken) ?? -1) + 1;
        db.BoardReports.Add(new BoardReport { BoardId = boardId, ReportId = reportId, Position = position, Cards = cards });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    public Task UpdateLinkAsync(BoardReport link, CancellationToken cancellationToken) =>
        db.BoardReports.Where(l => l.BoardId == link.BoardId && l.ReportId == link.ReportId)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Cards, link.Cards).SetProperty(l => l.Position, link.Position), cancellationToken);

    public Task RemoveLinkAsync(int boardId, int reportId, CancellationToken cancellationToken) =>
        db.BoardReports.Where(l => l.BoardId == boardId && l.ReportId == reportId).ExecuteDeleteAsync(cancellationToken);
}

/// <summary>
/// Fotos: se reemplazan enteras en una transacción (borrado, carga masiva con <see cref="SqlBulkCopy"/> y datos del reporte),
/// así nunca se ve una foto a medias.
/// </summary>
public sealed class SnapshotRepository(DashboardDbContext db) : ISnapshotRepository
{
    public async Task ReplaceAsync(Report report, IReadOnlyList<JsonObject> rows, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.ReportRows.Where(r => r.ReportId == report.Id).ExecuteDeleteAsync(cancellationToken);
            var table = new DataTable();
            table.Columns.Add("ReportId", typeof(int));
            table.Columns.Add("RowNumber", typeof(int));
            table.Columns.Add("Body", typeof(string));
            for (var i = 0; i < rows.Count; i++) table.Rows.Add(report.Id, i + 1, rows[i].ToJsonString());
            var connection = (SqlConnection)db.Database.GetDbConnection();
            using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, (SqlTransaction)transaction.GetDbTransaction())
                   { DestinationTableName = "dash.ReportRows", BulkCopyTimeout = 120 })
            {
                foreach (DataColumn column in table.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                await bulk.WriteToServerAsync(table, cancellationToken);
            }
            await db.Reports.Where(r => r.Id == report.Id).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.RefreshedAt, report.RefreshedAt)
                .SetProperty(r => r.RowTotal, report.RowTotal)
                .SetProperty(r => r.QueryDurationMs, report.QueryDurationMs)
                .SetProperty(r => r.TotalDurationMs, report.TotalDurationMs)
                .SetProperty(r => r.ScheduleError, report.ScheduleError), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task<List<JsonObject>> PageAsync(int reportId, int page, int pageSize, CancellationToken cancellationToken) =>
        Parse(await db.ReportRows.AsNoTracking().Where(r => r.ReportId == reportId).OrderBy(r => r.RowNumber)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(r => r.Body).ToListAsync(cancellationToken));

    public async Task<List<JsonObject>> AllAsync(int reportId, CancellationToken cancellationToken) =>
        Parse(await db.ReportRows.AsNoTracking().Where(r => r.ReportId == reportId).OrderBy(r => r.RowNumber)
            .Select(r => r.Body).ToListAsync(cancellationToken));

    private static List<JsonObject> Parse(List<string> bodies) => bodies.Select(b => JsonNode.Parse(b) as JsonObject ?? []).ToList();
}
