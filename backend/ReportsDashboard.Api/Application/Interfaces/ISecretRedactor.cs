using System.Text.Json.Nodes;

namespace ReportsDashboard.Application.Interfaces;

/// <summary>
/// Oculta contraseñas y cadenas de conexión conocidas antes de que lleguen al navegador, ya sea en un mensaje de error
/// o en una fila de un reporte (por ejemplo, un SELECT sobre la tabla de parámetros).
/// </summary>
public interface ISecretRedactor
{
    string Redact(string? text);
    List<JsonObject> RedactRows(List<JsonObject> rows);
}
