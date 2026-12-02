using Microsoft.Data.SqlClient;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Infrastructure.DataSources;

namespace ReportsDashboard.Infrastructure.Connections;

/// <summary>
/// Resuelve las conexiones al arrancar. La cuenta SQL del <c>.env</c> lee <c>dbo.Parameter</c> (límites y conexiones); después se
/// verifica que la cuenta de reportes sea de solo lectura y que el usuario de MongoDB no pueda escribir. Si algo falla, ese origen
/// queda deshabilitado con el motivo visible en el tablero y el resto sigue funcionando.
/// </summary>
public sealed class ConnectionBootstrapper(ConnectionState state, SqlConnectionFactory factory, MongoQuerySource mongo, ISecretRedactor redactor,
    ILogger<ConnectionBootstrapper> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await LoadSqlAsync(cancellationToken);
        await LoadMongoAsync(cancellationToken);
    }

    private async Task LoadSqlAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using (var bootstrap = factory.Create(state.EnvSql))
            {
                await bootstrap.OpenAsync(cancellationToken);
                var values = await ReadParametersAsync(bootstrap, cancellationToken);
                if (values.TryGetValue(state.ParameterName, out var connections) && !string.IsNullOrWhiteSpace(connections)) state.ApplyConnectionsParameter(connections);
                if (values.TryGetValue("DashboardConfig", out var config) && !string.IsNullOrWhiteSpace(config)) state.ApplyDashboardConfig(config);
                if (!state.HasSqlOverride) await SqlConnectionFactory.AssertReaderAsync(bootstrap, cancellationToken);
            }
            // The account that runs the reports must be read-only: the .env one (checked above) or the one from the parameter.
            if (state.HasSqlOverride)
            {
                await using var reader = factory.Create();
                await reader.OpenAsync(cancellationToken);
                await SqlConnectionFactory.AssertReaderAsync(reader, cancellationToken);
            }
            state.SetSql(true, "");
            logger.LogInformation("Conexión SQL lista (base {Database}, configuración desde {Source})", state.ActiveSql.Database, state.ConnectionsSource);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            state.SetSql(false, redactor.Redact(error.Message));
            logger.LogWarning("Conexión SQL deshabilitada: {Problem}", state.SqlProblem);
        }
    }

    // Both parameters are optional: if the table does not exist (208) or cannot be read (229), .env is used as is.
    private async Task<Dictionary<string, string>> ReadParametersAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string>();
        try
        {
            await using var command = new SqlCommand("SELECT ParameterID, ParameterValue FROM dbo.Parameter WHERE ParameterID IN (@config, @connections)", connection);
            command.Parameters.AddWithValue("@config", "DashboardConfig");
            command.Parameters.AddWithValue("@connections", state.ParameterName);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                if (!reader.IsDBNull(1)) values[Convert.ToString(reader.GetValue(0))!] = Convert.ToString(reader.GetValue(1))!;
        }
        catch (SqlException error) when (error.Number is 208 or 229)
        {
            logger.LogWarning("dbo.Parameter no disponible ({Reason}): se usa la configuración de .env", error.Number == 208 ? "no existe" : "sin permiso de lectura");
        }
        return values;
    }

    private async Task LoadMongoAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(state.ActiveMongo.Uri) && string.IsNullOrEmpty(state.ActiveMongo.Database)) return;
        try
        {
            await mongo.VerifyReadOnlyAsync(cancellationToken);
            state.SetMongo(true, "");
            logger.LogInformation("Conexión MongoDB lista (base {Database})", state.ActiveMongo.Database);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            state.SetMongo(false, redactor.Redact(error.Message));
            logger.LogWarning("Conexión MongoDB deshabilitada: {Problem}", state.MongoProblem);
        }
    }
}
