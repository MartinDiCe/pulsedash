using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Application.Settings;
using ReportsDashboard.Domain.Exceptions;
using ReportsDashboard.Domain.Rules;
using ReportsDashboard.Infrastructure.Connections;

namespace ReportsDashboard.Infrastructure.DataSources;

/// <summary>
/// Conexiones SQL Server de los reportes. TLS siempre activo; confiar en un certificado sin verificar es opcional y se avisa.
/// La cuenta <c>sa</c> no se acepta para ejecutar SQL configurable.
/// </summary>
public sealed class SqlConnectionFactory(ConnectionState connections)
{
    public SqlConnection Create(SqlConnectionSettings? settings = null, string? database = null)
    {
        var s = settings ?? connections.ActiveSql;
        if (string.IsNullOrEmpty(s.Server) || string.IsNullOrEmpty(s.Database) || string.IsNullOrEmpty(s.User) || string.IsNullOrEmpty(s.Password))
            throw new DashboardValidationException($"Configurar la conexión SQL en .env o en el parámetro {connections.ParameterName}");
        if (string.Equals(s.User, "sa", StringComparison.OrdinalIgnoreCase))
            throw new DashboardValidationException("La cuenta sa no se puede usar para ejecutar SQL configurable");
        // The CA certificates in /certs are added to the container's trust store at startup; the file must still be readable.
        if (!string.IsNullOrEmpty(s.CaFile) && !File.Exists(s.CaFile))
            throw new DashboardValidationException($"No se pudo leer el certificado de CA {Path.GetFileName(s.CaFile)}. Copiarlo en la carpeta certs del proyecto.");
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = $"{s.Server},{(int.TryParse(s.Port, out var port) ? port : 1433)}",
            InitialCatalog = database ?? s.Database,
            UserID = s.User,
            Password = s.Password,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = s.TrustServerCertificate,
            ApplicationName = "ReportsDashboard",
            ConnectTimeout = 10,
            MaxPoolSize = 4,
        };
        return new SqlConnection(builder.ConnectionString);
    }

    /// <summary>Falla si la cuenta es sysadmin, db_owner o db_datawriter en la base de la conexión.</summary>
    public static async Task AssertReaderAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            "SELECT IS_SRVROLEMEMBER('sysadmin'), IS_MEMBER('db_owner'), IS_MEMBER('db_datawriter')", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        for (var i = 0; i < 3; i++)
            if (!reader.IsDBNull(i) && Convert.ToInt32(reader.GetValue(i)) == 1)
                throw new DashboardValidationException("La cuenta SQL tiene permisos de escritura o administración");
    }
}

/// <summary>Ejecuta lotes T-SQL y convierte el último conjunto de resultados en filas JSON.</summary>
public sealed class SqlServerQuerySource(SqlConnectionFactory factory, ConnectionState connections) : ISqlQuerySource
{
    // The account must also be read-only in each extra database a report targets: checked once per database.
    private static readonly ConcurrentDictionary<string, bool> VerifiedDatabases = new(StringComparer.OrdinalIgnoreCase);

    public async Task<SourceRows> RunAsync(string query, string? database, CancellationToken cancellationToken)
    {
        var target = string.IsNullOrEmpty(database) || string.Equals(database, connections.ActiveSql.Database, StringComparison.OrdinalIgnoreCase) ? null : database;
        await using var connection = factory.Create(database: target);
        await connection.OpenAsync(cancellationToken);
        if (target is not null && !VerifiedDatabases.ContainsKey(target))
        {
            try { await SqlConnectionFactory.AssertReaderAsync(connection, cancellationToken); }
            catch (DashboardValidationException e) { throw new DashboardValidationException($"Base {target}: {e.Message}"); }
            VerifiedDatabases[target] = true;
        }
        // Same session options as SSMS and the previous Node client: with ARITHABORT OFF (the SqlClient default) SQL Server
        // compiles and caches separate plans, which can be much slower than what the user measured in SSMS.
        await using (var options = new SqlCommand("SET ARITHABORT ON", connection)) await options.ExecuteNonQueryAsync(cancellationToken);
        await using var command = new SqlCommand(query, connection) { CommandTimeout = connections.Limits.TimeoutSeconds };
        var watch = Stopwatch.StartNew();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        // A batch can return several result sets (or none before the final SELECT): the report keeps the last one.
        var maxRows = connections.Limits.MaxRows;
        List<JsonObject>? last = null;
        do
        {
            if (reader.FieldCount == 0) continue;
            var names = Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetName(i)).ToArray();
            var rows = new List<JsonObject>();
            while (await reader.ReadAsync(cancellationToken))
            {
                // One row over the limit is enough to report it; the rest is not read.
                if (rows.Count > maxRows) continue;
                var row = new JsonObject();
                for (var i = 0; i < names.Length; i++) row[names[i]] = ToJson(reader.IsDBNull(i) ? null : reader.GetValue(i));
                rows.Add(row);
            }
            last = rows;
        } while (await reader.NextResultAsync(cancellationToken));
        return new SourceRows(last ?? [], watch.ElapsedMilliseconds);
    }

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken)
    {
        await using var connection = factory.Create();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("SELECT name FROM sys.databases WHERE database_id > 4 AND state = 0 AND HAS_DBACCESS(name) = 1 ORDER BY name", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var name = reader.GetString(0);
            if (!SqlNames.BlockedSqlDatabases.Contains(name)) names.Add(name);
        }
        return names;
    }

    /// <summary>
    /// Valores en el mismo formato que las fotos existentes: fechas en ISO 8601 UTC con milisegundos, decimales como número,
    /// identificadores en mayúsculas y binarios en Base64.
    /// </summary>
    internal static JsonNode? ToJson(object? value) => value switch
    {
        null or DBNull => null,
        string s => s,
        bool b => b,
        byte or short or int or long => JsonValue.Create(Convert.ToInt64(value)),
        float or double => JsonValue.Create(Convert.ToDouble(value)),
        decimal m => m == decimal.Truncate(m) && Math.Abs(m) < 9_000_000_000_000_000m ? JsonValue.Create((long)m) : JsonValue.Create((double)m),
        DateTime dt => RowValues.Iso(dt),
        DateTimeOffset dto => RowValues.Iso(dto.UtcDateTime),
        TimeSpan ts => RowValues.Iso(DateTime.UnixEpoch + ts),
        Guid g => g.ToString().ToUpperInvariant(),
        byte[] bytes => Convert.ToBase64String(bytes),
        _ => value.ToString(),
    };
}
