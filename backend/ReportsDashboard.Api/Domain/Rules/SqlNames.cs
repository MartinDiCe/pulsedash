using System.Text.RegularExpressions;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Domain.Rules;

/// <summary>Nombres de bases que un reporte puede elegir. Las bases del sistema e internas quedan fuera.</summary>
public static partial class SqlNames
{
    public static readonly IReadOnlySet<string> BlockedSqlDatabases = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "master", "model", "msdb", "tempdb" };
    public static readonly IReadOnlySet<string> BlockedMongoDatabases = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "admin", "local", "config" };

    [GeneratedRegex(@"^[\w\-. $#@]{1,128}$")]
    private static partial Regex SqlDatabaseName();

    [GeneratedRegex(@"^[^/\. ""$*<>:|?]{1,63}$")]
    private static partial Regex MongoDatabaseName();

    /// <summary>Base SQL alternativa del mismo servidor; vacío devuelve <c>null</c> (la configurada).</summary>
    public static string? ValidDatabase(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var value = name.Trim();
        if (!SqlDatabaseName().IsMatch(value)) throw new DashboardValidationException("El nombre de la base de datos SQL no es válido");
        if (BlockedSqlDatabases.Contains(value)) throw new DashboardValidationException($"La base {value} es del sistema y no se puede consultar");
        return value;
    }

    /// <summary>Base MongoDB alternativa; vacío devuelve <c>null</c> (la configurada).</summary>
    public static string? ValidMongoDatabase(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var value = name.Trim();
        if (!MongoDatabaseName().IsMatch(value)) throw new DashboardValidationException("El nombre de la base de datos MongoDB no es válido");
        if (BlockedMongoDatabases.Contains(value)) throw new DashboardValidationException($"La base {value} es interna de MongoDB y no se puede consultar");
        return value;
    }
}
