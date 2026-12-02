using Microsoft.EntityFrameworkCore;
using ReportsDashboard.Domain.Entities;

namespace ReportsDashboard.Infrastructure.Persistence;

/// <summary>
/// Almacén propio del dashboard (esquema <c>dash</c>): reportes, fotos y tableros. Es una base distinta de las que consultan
/// los reportes y usa su propia cuenta con escritura.
/// </summary>
public sealed class DashboardDbContext(DbContextOptions<DashboardDbContext> options) : DbContext(options)
{
    public const string Schema = "dash";

    public DbSet<Report> Reports => Set<Report>();
    public DbSet<ReportRow> ReportRows => Set<ReportRow>();
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<BoardReport> BoardReports => Set<BoardReport>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema(Schema);
        model.Entity<Report>(e =>
        {
            e.ToTable("Reports");
            e.HasKey(r => r.Id);
            e.Property(r => r.Name).HasMaxLength(120).IsRequired();
            e.Property(r => r.Source).HasMaxLength(10).IsUnicode(false).IsRequired();
            e.Property(r => r.SqlDatabase).HasMaxLength(128);
            e.Property(r => r.Schedule).HasMaxLength(200).IsRequired();
            e.Property(r => r.ScheduleError).HasMaxLength(500);
        });
        model.Entity<ReportRow>(e =>
        {
            e.ToTable("ReportRows");
            e.HasKey(r => new { r.ReportId, r.RowNumber });
        });
        model.Entity<Board>(e =>
        {
            e.ToTable("Boards");
            e.HasKey(b => b.Id);
            e.Property(b => b.Name).HasMaxLength(120).IsRequired();
            e.HasMany(b => b.Reports).WithOne().HasForeignKey(r => r.BoardId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<BoardReport>(e =>
        {
            e.ToTable("BoardReports");
            e.HasKey(r => new { r.BoardId, r.ReportId });
        });
    }
}
