using System.Text.Json.Nodes;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Application.Settings;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Infrastructure.Connections;

/// <summary>
/// Conexiones activas. <c>.env</c> define la cuenta SQL de arranque; el JSON del parámetro <c>DashboardConnections</c>
/// (si existe) reemplaza la sección <c>sql</c> y/o <c>mongo</c>. Se completa una vez al arrancar.
/// </summary>
public sealed class ConnectionState(IConfiguration configuration) : IConnectionState
{
    public const string DefaultSqlProblem = "Falta configurar una cuenta SQL de solo lectura en .env";
    public const string DefaultMongoProblem = "Falta configurar MongoDB (en .env o en el parámetro DashboardConnections) con un usuario de solo lectura";

    private SqlConnectionSettings? sqlOverride;
    private MongoConnectionSettings? mongoOverride;
    private JsonObject? dashboardConfig;

    public string ParameterName => Setting("DASHBOARD_CONNECTIONS_PARAMETER") ?? "DashboardConnections";

    public SqlConnectionSettings EnvSql => new(Setting("DB_SERVER"), Setting("DB_PORT"), Setting("DB_NAME"), Setting("DB_USER"),
        configuration["DB_PASSWORD"], Setting("DB_TLS_CA_FILE"), Flag("DB_TRUST_SERVER_CERTIFICATE"));

    public MongoConnectionSettings EnvMongo => new(configuration["MONGO_URI"], Setting("MONGO_DB"), Setting("MONGO_TLS_CA_FILE"),
        Flag("MONGO_TLS_ALLOW_INVALID_CERTIFICATES"), Flag("MONGO_TLS_DISABLED"), Flag("MONGO_ALLOW_UNAUTHENTICATED"));

    public SqlConnectionSettings ActiveSql => sqlOverride ?? EnvSql;
    public MongoConnectionSettings ActiveMongo => mongoOverride ?? EnvMongo;
    public bool HasSqlOverride => sqlOverride is not null;
    public bool HasMongoOverride => mongoOverride is not null;
    public bool SqlReady { get; private set; }
    public string SqlProblem { get; private set; } = DefaultSqlProblem;
    public bool MongoReady { get; private set; }
    public string MongoProblem { get; private set; } = DefaultMongoProblem;
    public string ConfigSource => dashboardConfig is null ? "env" : "Parameter";
    public string ConnectionsSource { get; private set; } = "env";

    public DashboardLimits Limits => new(
        Clamp(ConfigNumber("maxRows") ?? Number("MAX_ROWS") ?? 2000, 1, 10000),
        Clamp(ConfigNumber("pageSize") ?? Number("PAGE_SIZE") ?? 50, 1, 200),
        Clamp(ConfigNumber("timeoutSeconds") ?? Number("QUERY_TIMEOUT_SECONDS") ?? 20, 1, 60));

    public IReadOnlyList<string> SecurityWarnings()
    {
        var warnings = new List<string>();
        var s = ActiveSql;
        var m = ActiveMongo;
        if (!string.IsNullOrEmpty(s.Server) && s.TrustServerCertificate) warnings.Add("SQL Server: conexión cifrada sin verificar el certificado del servidor.");
        if (!string.IsNullOrEmpty(m.Uri) && m.TlsDisabled) warnings.Add("MongoDB: conexión sin cifrar (TLS desactivado).");
        if (!string.IsNullOrEmpty(m.Uri) && m.AllowUnauthenticated) warnings.Add("MongoDB: conexión sin usuario; el solo lectura depende solo de las validaciones del dashboard.");
        return warnings;
    }

    /// <summary>Aplica el JSON de <c>DashboardConnections</c>: cada sección presente reemplaza a la del <c>.env</c>.</summary>
    public void ApplyConnectionsParameter(string value)
    {
        JsonObject parsed;
        try { parsed = JsonNode.Parse(value) as JsonObject ?? throw new DashboardValidationException($"El parámetro {ParameterName} debe ser un objeto con \"sql\" y/o \"mongo\""); }
        catch (System.Text.Json.JsonException) { throw new DashboardValidationException($"El parámetro {ParameterName} no es JSON válido"); }
        if (parsed["sql"] is JsonObject sql)
            sqlOverride = new SqlConnectionSettings(Text(sql["server"]), Text(sql["port"]), Text(sql["database"]), Text(sql["user"]), Text(sql["password"]),
                Text(sql["caFile"]), IsTrue(sql["trustServerCertificate"]));
        if (parsed["mongo"] is JsonObject mongo)
            mongoOverride = new MongoConnectionSettings(Text(mongo["uri"]), Text(mongo["database"]), Text(mongo["caFile"]), IsTrue(mongo["allowInvalidCertificates"]),
                mongo["tls"] is JsonValue tls && tls.GetValueKind() == System.Text.Json.JsonValueKind.False, IsTrue(mongo["allowUnauthenticated"]));
        ConnectionsSource = "Parameter";
    }

    /// <summary>Aplica <c>DashboardConfig</c> (límites), que debe apuntar al mismo servidor y base que la conexión activa.</summary>
    public void ApplyDashboardConfig(string value)
    {
        var parsed = JsonNode.Parse(value) as JsonObject ?? throw new DashboardValidationException("DashboardConfig no es un objeto JSON");
        var expectedServer = sqlOverride?.Server ?? Setting("DB_TARGET_SERVER") ?? Setting("DB_SERVER");
        if (Text(parsed["server"]) != expectedServer || Text(parsed["database"]) != ActiveSql.Database)
            throw new DashboardValidationException("DashboardConfig apunta a una conexión distinta de la configurada");
        dashboardConfig = parsed;
    }

    public void SetSql(bool ready, string problem) { SqlReady = ready; SqlProblem = problem; }
    public void SetMongo(bool ready, string problem) { MongoReady = ready; MongoProblem = problem; }

    private string? Setting(string key) => string.IsNullOrWhiteSpace(configuration[key]) ? null : configuration[key]!.Trim();
    private bool Flag(string key) => (Setting(key) ?? "").ToLowerInvariant() is "1" or "true" or "yes" or "si" or "sí";
    private int? Number(string key) => int.TryParse(Setting(key), out var value) && value != 0 ? value : null;
    private int? ConfigNumber(string key)
    {
        var value = Domain.Rules.RowValues.Number(dashboardConfig?[key]);
        return double.IsFinite(value) && value != 0 ? (int)value : null;
    }
    private static int Clamp(int value, int min, int max) => Math.Min(Math.Max(value, min), max);
    private static string? Text(JsonNode? node) => Domain.Rules.RowValues.Text(node);
    private static bool IsTrue(JsonNode? node) => node is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.True;
}
