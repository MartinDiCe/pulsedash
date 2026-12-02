namespace ReportsDashboard.Application.Interfaces;

/// <summary>Ejecuta acciones de forma reactiva y registra los errores en un solo lugar, sin acoplarse a HTTP.</summary>
public interface IServiceExecutor
{
    IObservable<T> ExecuteAsync<T>(Func<IObservable<T>> action);
}
