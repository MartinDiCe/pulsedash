using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReportsDashboard.Domain.Rules;

/// <summary>
/// Conversión de los valores de una fila (JSON) con la misma semántica que el front y que las fotos guardadas:
/// texto, número y fecha se leen igual que en JavaScript (<c>String()</c>, <c>Number()</c>, <c>Date.parse()</c>).
/// </summary>
public static class RowValues
{
    /// <summary>Texto del valor. <c>null</c> o ausente devuelven <c>null</c>.</summary>
    public static string? Text(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
        JsonValue v when v.GetValueKind() == JsonValueKind.True => "true",
        JsonValue v when v.GetValueKind() == JsonValueKind.False => "false",
        JsonValue v when v.GetValueKind() == JsonValueKind.Null => null,
        _ => node.ToJsonString(),
    };

    /// <summary>Número como <c>Number()</c> de JavaScript: <c>null</c> es 0; ausente, texto no numérico u objetos son NaN.</summary>
    public static double Number(JsonObject row, string field)
    {
        if (!row.TryGetPropertyValue(field, out var node)) return double.NaN;
        return Number(node);
    }

    public static double Number(JsonNode? node)
    {
        if (node is null) return 0;
        if (node is not JsonValue v) return double.NaN;
        switch (v.GetValueKind())
        {
            case JsonValueKind.Number: return double.Parse(v.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
            case JsonValueKind.True: return 1;
            case JsonValueKind.False: return 0;
            case JsonValueKind.Null: return 0;
            case JsonValueKind.String:
                var s = v.GetValue<string>().Trim();
                if (s.Length == 0) return 0;
                return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN;
            default: return double.NaN;
        }
    }

    /// <summary>Milisegundos de una fecha como <c>Date.parse()</c>; NaN si no es una fecha.</summary>
    public static double Date(JsonNode? node)
    {
        var text = node is null ? null : Text(node);
        if (string.IsNullOrWhiteSpace(text)) return double.NaN;
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToUnixTimeMilliseconds() : double.NaN;
    }

    /// <summary>Formato de fecha de las fotos: ISO 8601 en UTC con milisegundos.</summary>
    public static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>Valor del campo o <c>null</c>, copiado para poder usarlo en otra fila.</summary>
    public static JsonNode? Copy(JsonObject row, string field) => row.TryGetPropertyValue(field, out var node) ? node?.DeepClone() : null;
}
