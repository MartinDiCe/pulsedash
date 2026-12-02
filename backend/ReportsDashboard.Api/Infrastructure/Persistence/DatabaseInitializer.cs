using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ReportsDashboard.Infrastructure.Persistence;

/// <summary>
/// Prepara el almacén al arrancar: crea la base si falta (cuando la cuenta puede), aplica el esquema, importa una sola vez
/// los datos de la versión anterior (SQLite) si el almacén está vacío y crea el primer tablero.
/// </summary>
public sealed class DatabaseInitializer(IServiceProvider services, IConfiguration configuration, ILogger<DatabaseInitializer> logger)
{
    public static string StoreConnectionString(IConfiguration configuration) =>
        configuration["DASHBOARD_STORE_CONNECTION"] is { Length: > 0 } value ? value
        : configuration.GetConnectionString("DashboardStore")
          ?? throw new InvalidOperationException("Falta DASHBOARD_STORE_CONNECTION: la cadena de conexión del almacén del dashboard (SQL Server con permisos de escritura).");

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var connectionString = StoreConnectionString(configuration);
        await EnsureDatabaseAsync(connectionString, cancellationToken);
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DashboardDbContext>();
        await db.Database.ExecuteSqlRawAsync(DashboardSchema.Script, cancellationToken);
        if (!await db.Reports.AnyAsync(cancellationToken) && !await db.Boards.AnyAsync(cancellationToken))
            await ImportSqliteAsync(connectionString, cancellationToken);
        if (!await db.Boards.AnyAsync(cancellationToken))
        {
            db.Boards.Add(new Domain.Entities.Board { Name = "Tablero principal" });
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    // The store server may still be starting (e.g. the compose container): retry for about a minute.
    private async Task EnsureDatabaseAsync(string connectionString, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        builder.InitialCatalog = "master";
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var connection = new SqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);
                await using var command = new SqlCommand("IF DB_ID(@name) IS NULL AND HAS_PERMS_BY_NAME(NULL, NULL, 'CREATE ANY DATABASE') = 1 EXEC('CREATE DATABASE ' + @quoted)", connection);
                command.Parameters.AddWithValue("@name", database);
                command.Parameters.AddWithValue("@quoted", "[" + database.Replace("]", "]]") + "]");
                await command.ExecuteNonQueryAsync(cancellationToken);
                return;
            }
            catch (SqlException error) when (attempt < 30)
            {
                logger.LogInformation("Almacén no disponible todavía ({Message}); reintento {Attempt}/30", error.Message, attempt);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }

    /// <summary>
    /// Copia reportes, fotos y tableros de la versión anterior conservando sus identificadores, porque los combinados y los
    /// tableros los referencian. Solo corre con el almacén vacío, así que no pisa datos.
    /// </summary>
    private async Task ImportSqliteAsync(string connectionString, CancellationToken cancellationToken)
    {
        var path = configuration["SNAPSHOT_DB"] ?? "/data/dashboard.sqlite";
        if (!File.Exists(path)) return;
        logger.LogInformation("Importando reportes y tableros de {Path}", path);
        await using var sqlite = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly }.ConnectionString);
        await sqlite.OpenAsync(cancellationToken);
        var reportColumns = await ColumnsAsync(sqlite, "reports", cancellationToken);
        string Col(string name, string fallback) => reportColumns.Contains(name) ? name : fallback;

        var reports = await TableAsync(sqlite, $"SELECT id, name, {Col("source", "'sql'")}, {Col("sql_database", "NULL")}, query, cards, refreshed_at, row_count, " +
            $"{Col("query_duration_ms", "NULL")}, {Col("total_duration_ms", "NULL")}, {Col("schedule", "'off'")}, {Col("schedule_error", "NULL")}, {Col("schedule_attempt_at", "NULL")} FROM reports",
            ["Id", "Name", "Source", "SqlDatabase", "Query", "Cards", "RefreshedAt", "RowTotal", "QueryDurationMs", "TotalDurationMs", "Schedule", "ScheduleError", "ScheduleAttemptAt"],
            cancellationToken);
        var rows = await TableAsync(sqlite, "SELECT report_id, row_number, body FROM report_rows WHERE report_id IN (SELECT id FROM reports)", ["ReportId", "RowNumber", "Body"], cancellationToken);
        var boards = await TableAsync(sqlite, "SELECT id, name FROM boards", ["Id", "Name"], cancellationToken);
        var links = await TableAsync(sqlite, "SELECT board_id, report_id, position, cards FROM board_reports WHERE report_id IN (SELECT id FROM reports) AND board_id IN (SELECT id FROM boards)",
            ["BoardId", "ReportId", "Position", "Cards"], cancellationToken);

        await using var store = new SqlConnection(connectionString);
        await store.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await store.BeginTransactionAsync(cancellationToken);
        foreach (var (table, data) in new[] { ("dash.Reports", reports), ("dash.ReportRows", rows), ("dash.Boards", boards), ("dash.BoardReports", links) })
        {
            using var bulk = new SqlBulkCopy(store, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.CheckConstraints, transaction) { DestinationTableName = table, BulkCopyTimeout = 300 };
            foreach (DataColumn column in data.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            await bulk.WriteToServerAsync(data, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Importados {Reports} reportes, {Rows} filas de fotos y {Boards} tableros", reports.Rows.Count, rows.Rows.Count, boards.Rows.Count);
    }

    private static async Task<HashSet<string>> ColumnsAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({table})";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(cancellationToken)) names.Add(reader.GetString(1));
        return names;
    }

    private static async Task<DataTable> TableAsync(SqliteConnection connection, string sql, string[] names, CancellationToken cancellationToken)
    {
        var table = new DataTable();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var dates = names.Select(n => n.EndsWith("At", StringComparison.Ordinal)).ToArray();
        for (var i = 0; i < names.Length; i++) table.Columns.Add(names[i], dates[i] ? typeof(DateTime) : typeof(object));
        while (await reader.ReadAsync(cancellationToken))
        {
            var values = new object[names.Length];
            for (var i = 0; i < names.Length; i++)
            {
                var value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                values[i] = dates[i]
                    ? value is string text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date) ? date : DBNull.Value
                    : value ?? DBNull.Value;
            }
            table.Rows.Add(values);
        }
        return table;
    }
}
