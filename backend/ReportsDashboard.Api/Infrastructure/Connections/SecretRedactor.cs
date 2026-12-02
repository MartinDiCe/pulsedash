using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ReportsDashboard.Application.Interfaces;

namespace ReportsDashboard.Infrastructure.Connections;

/// <summary>
/// Reemplaza por <c>***</c> las contraseñas y cadenas de conexión conocidas (de <c>.env</c> y de <c>DashboardConnections</c>)
/// y la parte de usuario de cualquier URI de MongoDB.
/// </summary>
public sealed partial class SecretRedactor(IConfiguration configuration, ConnectionState connections) : ISecretRedactor
{
    [GeneratedRegex(@"^[a-z+]+://[^:/@]*:([^@]*)@", RegexOptions.IgnoreCase)]
    private static partial Regex UriPassword();

    [GeneratedRegex(@"(mongodb(?:\+srv)?://)[^@\s/""]+@", RegexOptions.IgnoreCase)]
    private static partial Regex MongoUserInfo();

    private IEnumerable<string> KnownSecrets()
    {
        string? Password(string? uri) => uri is null ? null : UriPassword().Match(uri) is { Success: true } m ? m.Groups[1].Value : null;
        var values = new[]
        {
            configuration["MONGO_URI"], configuration["DB_PASSWORD"], configuration["STORE_SA_PASSWORD"],
            connections.HasSqlOverride ? connections.ActiveSql.Password : null,
            connections.HasMongoOverride ? connections.ActiveMongo.Uri : null,
            Password(configuration["MONGO_URI"]), Password(connections.HasMongoOverride ? connections.ActiveMongo.Uri : null),
        };
        var all = new HashSet<string>();
        foreach (var value in values)
        {
            if (string.IsNullOrEmpty(value) || value.Length < 4) continue;
            all.Add(value);
            try { all.Add(Uri.UnescapeDataString(value)); } catch (UriFormatException) { }
        }
        return all.OrderByDescending(s => s.Length);
    }

    public string Redact(string? text)
    {
        var result = text ?? "Ocurrió un error";
        foreach (var secret in KnownSecrets()) result = result.Replace(secret, "***", StringComparison.Ordinal);
        return MongoUserInfo().Replace(result, "$1***@");
    }

    public List<JsonObject> RedactRows(List<JsonObject> rows)
    {
        foreach (var row in rows)
        {
            foreach (var key in row.Select(p => p.Key).ToList())
            {
                if (row[key] is JsonValue value && value.GetValueKind() == JsonValueKind.String)
                {
                    var text = value.GetValue<string>();
                    var clean = Redact(text);
                    if (clean != text) row[key] = clean;
                }
            }
        }
        return rows;
    }
}
