using System.Diagnostics;
using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Exceptions;
using ReportsDashboard.Domain.Rules;
using ReportsDashboard.Infrastructure.Connections;

namespace ReportsDashboard.Infrastructure.DataSources;

/// <summary>
/// Cliente MongoDB de los reportes: solo <c>find</c> y <c>aggregate</c>, con preferencia por secundarios. TLS activo salvo que se
/// desactive explícitamente; un usuario con permisos de escritura deshabilita el origen.
/// </summary>
public sealed partial class MongoQuerySource(ConnectionState connections) : IMongoQuerySource, IDisposable
{
    private static readonly HashSet<string> WriteActions =
    [
        "insert", "update", "remove", "createCollection", "dropCollection", "dropDatabase", "createIndex", "dropIndex", "renameCollectionSameDB",
        "collMod", "convertToCapped", "emptycapped", "dropUser", "createUser", "grantRole", "revokeRole",
    ];

    private readonly Lock gate = new();
    private MongoClient? client;

    [GeneratedRegex(@"[?&](tls|ssl)=false\b", RegexOptions.IgnoreCase)]
    private static partial Regex TlsDisabledInUri();

    private MongoClient Client()
    {
        lock (gate)
        {
            if (client is not null) return client;
            var s = connections.ActiveMongo;
            if (string.IsNullOrEmpty(s.Uri) || string.IsNullOrEmpty(s.Database))
                throw new DashboardValidationException($"Configurar la conexión MongoDB en .env o en el parámetro {connections.ParameterName}");
            var settings = MongoClientSettings.FromConnectionString(s.Uri);
            if (s.TlsDisabled) settings.UseTls = false;
            else
            {
                if (TlsDisabledInUri().IsMatch(s.Uri))
                    throw new DashboardValidationException("La URI de MongoDB desactiva TLS; quitar tls=false o ssl=false, o usar MONGO_TLS_DISABLED=true");
                // The CA certificates in /certs are added to the container's trust store at startup; the file must still be readable.
                if (!string.IsNullOrEmpty(s.CaFile) && !File.Exists(s.CaFile))
                    throw new DashboardValidationException($"No se pudo leer el certificado de CA {Path.GetFileName(s.CaFile)}. Copiarlo en la carpeta certs del proyecto.");
                settings.UseTls = true;
                if (s.AllowInvalidCertificates) settings.AllowInsecureTls = true;
            }
            settings.ApplicationName = "ReportsDashboard";
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(10);
            settings.MaxConnectionPoolSize = 2;
            settings.ReadPreference = ReadPreference.SecondaryPreferred;
            return client = new MongoClient(settings);
        }
    }

    private IMongoDatabase Database(string? name) => Client().GetDatabase(SqlNames.ValidMongoDatabase(name) ?? connections.ActiveMongo.Database);

    /// <summary>
    /// Comprueba al arrancar que el usuario no pueda escribir. Sin usuario no hay privilegios que revisar: solo se acepta con
    /// <c>MONGO_ALLOW_UNAUTHENTICATED</c>, y entonces el solo lectura depende de que el dashboard solo ejecuta find/aggregate.
    /// </summary>
    public async Task VerifyReadOnlyAsync(CancellationToken cancellationToken)
    {
        var status = await Database(null).RunCommandAsync<BsonDocument>(new BsonDocument { { "connectionStatus", 1 }, { "showPrivileges", true } }, cancellationToken: cancellationToken);
        var auth = status.GetValue("authInfo", new BsonDocument()).AsBsonDocument;
        var users = auth.GetValue("authenticatedUsers", new BsonArray()).AsBsonArray;
        if (users.Count == 0 && !connections.ActiveMongo.AllowUnauthenticated)
            throw new DashboardValidationException("La conexión MongoDB no usa autenticación; configurar un usuario con rol read o usar MONGO_ALLOW_UNAUTHENTICATED=true");
        var privileges = auth.GetValue("authenticatedUserPrivileges", new BsonArray()).AsBsonArray;
        var writes = privileges.OfType<BsonDocument>()
            .SelectMany(p => p.GetValue("actions", new BsonArray()).AsBsonArray.Select(a => a.ToString() ?? ""))
            .Any(a => WriteActions.Contains(a));
        if (writes) throw new DashboardValidationException("El usuario MongoDB tiene permisos de escritura o administración");
    }

    public string Validate(string? text) => MongoQuerySpec.Parse(text).Text;

    public async Task<SourceRows> RunAsync(string text, CancellationToken cancellationToken)
    {
        var spec = MongoQuerySpec.Parse(text);
        var collection = Database(spec.Database).GetCollection<BsonDocument>(spec.Collection);
        var limits = connections.Limits;
        var maxTime = TimeSpan.FromSeconds(limits.TimeoutSeconds);
        var watch = Stopwatch.StartNew();
        List<BsonDocument> documents;
        if (spec.Pipeline is not null)
        {
            var stages = spec.Pipeline.Select(s => s.AsBsonDocument).Append(new BsonDocument("$limit", limits.MaxRows + 1));
            documents = await (await collection.AggregateAsync<BsonDocument>(PipelineDefinition<BsonDocument, BsonDocument>.Create(stages),
                new AggregateOptions { MaxTime = maxTime }, cancellationToken)).ToListAsync(cancellationToken);
        }
        else
        {
            var limit = spec.Limit is > 0 ? Math.Min(spec.Limit.Value, limits.MaxRows + 1) : limits.MaxRows + 1;
            var find = collection.Find(spec.Filter ?? new BsonDocument(), new FindOptions { MaxTime = maxTime }).Limit(limit);
            if (spec.Projection is not null) find = find.Project<BsonDocument>(spec.Projection);
            if (spec.Sort is not null) find = find.Sort(spec.Sort);
            documents = await find.ToListAsync(cancellationToken);
        }
        return new SourceRows(documents.Select(MongoQuerySpec.ToRow).ToList(), watch.ElapsedMilliseconds);
    }

    public async Task<IReadOnlyList<string>> ListCollectionsAsync(string? database, CancellationToken cancellationToken)
    {
        var names = await (await Database(database).ListCollectionNamesAsync(new ListCollectionNamesOptions { AuthorizedCollections = true }, cancellationToken))
            .ToListAsync(cancellationToken);
        return names.Where(n => !n.StartsWith("system.", StringComparison.Ordinal)).Order(StringComparer.Create(System.Globalization.CultureInfo.InvariantCulture, true)).ToList();
    }

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken)
    {
        var names = await (await Client().ListDatabaseNamesAsync(new ListDatabaseNamesOptions { AuthorizedDatabases = true }, cancellationToken)).ToListAsync(cancellationToken);
        return names.Where(n => !SqlNames.BlockedMongoDatabases.Contains(n)).Order(StringComparer.Create(System.Globalization.CultureInfo.InvariantCulture, true)).ToList();
    }

    public void Dispose() => client?.Dispose();
}
