using ReportsDashboard.Application.Settings;

namespace ReportsDashboard.Application.Interfaces;

/// <summary>
/// Conexiones activas y su estado. Se resuelven al arrancar: <c>.env</c> y, si existe, el parámetro
/// <c>DashboardConnections</c> de <c>dbo.Parameter</c>. Las credenciales nunca salen del servidor.
/// </summary>
public interface IConnectionState
{
    SqlConnectionSettings ActiveSql { get; }
    MongoConnectionSettings ActiveMongo { get; }
    DashboardLimits Limits { get; }
    bool SqlReady { get; }
    string SqlProblem { get; }
    bool MongoReady { get; }
    string MongoProblem { get; }
    /// <summary><c>Parameter</c> si los límites vienen de <c>DashboardConfig</c>; si no, <c>env</c>.</summary>
    string ConfigSource { get; }
    /// <summary><c>Parameter</c> si las conexiones vienen de <c>DashboardConnections</c>; si no, <c>env</c>.</summary>
    string ConnectionsSource { get; }
    /// <summary>Opciones de seguridad reducida activas, para avisar en el tablero.</summary>
    IReadOnlyList<string> SecurityWarnings();
}
