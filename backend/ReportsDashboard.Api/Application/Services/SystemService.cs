using System.Reactive.Linq;
using System.Text.RegularExpressions;
using ReportsDashboard.Application.DTOs;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Application.Services;

/// <summary>Configuración visible, marca blanca y sugerencias del editor (bases y colecciones).</summary>
public interface ISystemService
{
    ConfigDto GetConfig();
    BrandingDto GetBranding();
    IObservable<IReadOnlyList<string>> SqlDatabasesAsync();
    IObservable<IReadOnlyList<string>> MongoDatabasesAsync();
    IObservable<IReadOnlyList<string>> MongoCollectionsAsync(string? database);
}

public sealed partial class SystemService(
    IServiceExecutor executor, IConnectionState connections, ISqlQuerySource sql, IMongoQuerySource mongo, IConfiguration configuration,
    ILogger<SystemService> logger) : ISystemService
{
    public const string DefaultName = "PulseDash";
    public const string DefaultSubtitle = "Reportes e indicadores de tu operación";

    public ConfigDto GetConfig()
    {
        var limits = connections.Limits;
        return new ConfigDto(limits.MaxRows, limits.PageSize, limits.TimeoutSeconds, connections.ActiveSql.Database, connections.ConfigSource,
            connections.ConnectionsSource, connections.SqlReady, connections.SqlProblem, connections.ActiveMongo.Database, connections.MongoReady,
            connections.MongoProblem, connections.SecurityWarnings());
    }

    [GeneratedRegex("^#[0-9a-fA-F]{3}([0-9a-fA-F]{3})?$")]
    private static partial Regex HexColor();

    public BrandingDto GetBranding()
    {
        string Setting(string key) => (configuration[key] ?? "").Trim();
        string Color(string key) => HexColor().IsMatch(Setting(key)) ? Setting(key) : "";
        // Logo files are names inside the mounted branding folder; anything else (paths, missing files) is ignored.
        string File(string key)
        {
            var name = Path.GetFileName(Setting(key));
            var folder = configuration["BRANDING_DIR"] ?? "/branding";
            return name.Length > 0 && System.IO.File.Exists(Path.Combine(folder, name)) ? "/branding/" + Uri.EscapeDataString(name) : "";
        }
        var name = Setting("BRAND_NAME") is { Length: > 0 } n ? n : DefaultName;
        return new BrandingDto(name, Setting("BRAND_SUBTITLE") is { Length: > 0 } s ? s : DefaultSubtitle,
            Setting("BRAND_TITLE") is { Length: > 0 } t ? t : name, File("BRAND_LOGO"), File("BRAND_PARTNER_LOGO"), File("BRAND_FAVICON"),
            Color("BRAND_COLOR"), Color("BRAND_NAV_COLOR"),
            // Guided tour: "auto" starts by itself the first time, "manual" only from the Guide button, "off" hides it.
            Setting("PULSEDASH_TOUR").ToLowerInvariant() is "manual" or "off" ? Setting("PULSEDASH_TOUR").ToLowerInvariant() : "auto");
    }

    // Suggestions only: if the account cannot list databases, the editor just shows none.
    public IObservable<IReadOnlyList<string>> SqlDatabasesAsync() => Suggestions(async ct =>
    {
        if (!connections.SqlReady) return [];
        return await sql.ListDatabasesAsync(ct);
    });

    public IObservable<IReadOnlyList<string>> MongoDatabasesAsync() => Suggestions(async ct =>
    {
        if (!connections.MongoReady) return [];
        return await mongo.ListDatabasesAsync(ct);
    });

    public IObservable<IReadOnlyList<string>> MongoCollectionsAsync(string? database) => executor.ExecuteAsync(() => Observable.FromAsync(async ct =>
    {
        if (!connections.MongoReady) throw new DashboardValidationException(connections.MongoProblem);
        return await mongo.ListCollectionsAsync(database, ct);
    }));

    private IObservable<IReadOnlyList<string>> Suggestions(Func<CancellationToken, Task<IReadOnlyList<string>>> load) =>
        Observable.FromAsync(async ct =>
        {
            try { return await load(ct); }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogInformation("Sin sugerencias de bases: {Message}", error.Message);
                return (IReadOnlyList<string>)[];
            }
        });
}
