using System.Reactive.Linq;
using ReportsDashboard.Application.Interfaces;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Application.Services;

/// <summary>
/// Envuelve la lógica de los servicios en un observable diferido: registra los errores con su severidad y los relanza para que
/// el middleware de errores arme la respuesta HTTP.
/// </summary>
public sealed class ReactiveServiceExecutor(ILogger<ReactiveServiceExecutor> logger, ISecretRedactor redactor) : IServiceExecutor
{
    public IObservable<T> ExecuteAsync<T>(Func<IObservable<T>> action) =>
        Observable.Defer(action).Catch<T, Exception>(error =>
        {
            // Expected problems (bad input, missing records, failed report queries) are warnings; anything else is an error.
            if (error is DashboardValidationException or NotFoundException or ConflictException or ExecutionFailedException)
                logger.LogWarning("{Error}: {Message}", error.GetType().Name, redactor.Redact(error.Message));
            else
                logger.LogError(error, "Error no controlado en un servicio: {Message}", redactor.Redact(error.Message));
            return Observable.Throw<T>(error);
        });
}
