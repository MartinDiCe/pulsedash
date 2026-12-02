using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ReportsDashboard.Domain.Rules;

/// <summary>
/// Calcula los indicadores de un reporte sobre su foto: filtros (WHERE), agrupación, conteo/suma/promedio y umbral mínimo.
/// Las tarjetas de tipo tabla devuelven las filas que pasan sus filtros; el navegador agrupa, ordena y exporta.
/// </summary>
public static class CardEvaluator
{
    /// <summary>Un resultado por tarjeta, en el mismo orden.</summary>
    public static JsonArray Summarize(IReadOnlyList<JsonObject> rows, JsonArray cards)
    {
        var result = new JsonArray();
        foreach (var node in cards)
        {
            if (node is not JsonObject card) continue;
            var filtered = rows.Where(row => Matches(row, card)).ToList();
            result.Add(Str(card, "type") == "table" ? TableCard(card, filtered) : MetricCard(card, filtered));
        }
        return result;
    }

    private static JsonObject TableCard(JsonObject card, List<JsonObject> filtered)
    {
        var rows = new JsonArray();
        foreach (var row in filtered) rows.Add(row.DeepClone());
        return new JsonObject { ["id"] = card["id"]?.DeepClone(), ["title"] = card["title"]?.DeepClone(), ["type"] = "table", ["rows"] = rows, ["total"] = filtered.Count, ["values"] = new JsonArray() };
    }

    private static JsonObject MetricCard(JsonObject card, List<JsonObject> filtered)
    {
        var groupField = Str(card, "groupField");
        var valueField = Str(card, "valueField") ?? "";
        var groups = new Dictionary<string, (int Count, double Sum)>();
        var order = new List<string>();
        foreach (var row in filtered)
        {
            var key = string.IsNullOrEmpty(groupField) ? "Total" : RowValues.Text(row[groupField]) ?? "(vacío)";
            if (!groups.TryGetValue(key, out var current)) { current = (0, 0); order.Add(key); }
            var value = RowValues.Number(row, valueField);
            groups[key] = (current.Count + 1, current.Sum + (double.IsNaN(value) ? 0 : value));
        }
        var operation = Str(card, "operation");
        var values = order.Select(label =>
        {
            var (count, sum) = groups[label];
            var value = operation == "sum" ? sum : operation == "avg" ? sum / count : count;
            return (label, value);
        });
        var minCount = RowValues.Number(card["minCount"]);
        if (!double.IsNaN(minCount) && minCount != 0) values = values.Where(v => v.value >= minCount);
        var list = new JsonArray();
        foreach (var (label, value) in values) list.Add(new JsonObject { ["label"] = label, ["value"] = value });
        return new JsonObject { ["id"] = card["id"]?.DeepClone(), ["title"] = card["title"]?.DeepClone(), ["values"] = list };
    }

    /// <summary>
    /// Condiciones de la tarjeta combinadas de izquierda a derecha con Y/O. Sin condiciones, se usa el filtro simple
    /// anterior (campo = valor) si existe.
    /// </summary>
    public static bool Matches(JsonObject row, JsonObject card)
    {
        if (card["filters"] is not JsonArray filters || filters.Count == 0)
        {
            var field = Str(card, "filterField");
            if (string.IsNullOrEmpty(field)) return true;
            return (RowValues.Text(row[field]) ?? "") == (RowValues.Text(card["filterValue"]) ?? "");
        }
        var matched = false;
        for (var i = 0; i < filters.Count; i++)
        {
            if (filters[i] is not JsonObject filter) continue;
            if (i == 0) matched = FilterMatches(row, filter);
            else matched = Str(filter, "join") == "or" ? matched || FilterMatches(row, filter) : matched && FilterMatches(row, filter);
        }
        return matched;
    }

    internal static bool FilterMatches(JsonObject row, JsonObject filter)
    {
        var field = Str(filter, "field") ?? "";
        var present = row.TryGetPropertyValue(field, out var raw);
        var comparison = Str(filter, "comparison");
        var rawText = present ? RowValues.Text(raw) : null;
        if (comparison == "exists") return !string.IsNullOrEmpty(rawText);
        if (comparison == "notExists") return string.IsNullOrEmpty(rawText);
        var type = Str(filter, "type") ?? "auto";
        var right = filter["value"];
        switch (type)
        {
            case "integer" or "decimal":
            {
                var l = present ? RowValues.Number(raw) : double.NaN;
                var r = RowValues.Number(right);
                return double.IsFinite(l) && double.IsFinite(r) && Compare(comparison, l, r, l.ToString(System.Globalization.CultureInfo.InvariantCulture), r.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            case "date" or "datetime":
            {
                var l = RowValues.Date(raw);
                var r = RowValues.Date(right);
                return double.IsFinite(l) && double.IsFinite(r) && Compare(comparison, l, r, l.ToString(System.Globalization.CultureInfo.InvariantCulture), r.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            case "boolean":
            {
                var l = IsTrue(rawText);
                var r = IsTrue(RowValues.Text(right));
                return Compare(comparison, l ? 1 : 0, r ? 1 : 0, l ? "true" : "false", r ? "true" : "false");
            }
            default:
            {
                var l = (rawText ?? "").ToLowerInvariant();
                var r = (RowValues.Text(right) ?? "").ToLowerInvariant();
                return CompareText(comparison, l, r);
            }
        }
    }

    private static bool IsTrue(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";

    private static bool Compare(string? comparison, double l, double r, string lText, string rText) => comparison switch
    {
        "eq" => l == r,
        "ne" => l != r,
        "gt" => l > r,
        "gte" => l >= r,
        "lt" => l < r,
        "lte" => l <= r,
        _ => CompareText(comparison, lText, rText),
    };

    private static bool CompareText(string? comparison, string l, string r)
    {
        switch (comparison)
        {
            case "eq": return l == r;
            case "ne": return l != r;
            case "contains": return l.Contains(r, StringComparison.Ordinal);
            case "notContains": return !l.Contains(r, StringComparison.Ordinal);
            case "like" or "notLike":
                var pattern = "^" + Regex.Escape(r).Replace("%", ".*").Replace("_", ".") + "$";
                var match = Regex.IsMatch(l, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                return comparison == "like" ? match : !match;
            case "gt": return string.CompareOrdinal(l, r) > 0;
            case "gte": return string.CompareOrdinal(l, r) >= 0;
            case "lt": return string.CompareOrdinal(l, r) < 0;
            case "lte": return string.CompareOrdinal(l, r) <= 0;
            default: return false;
        }
    }

    private static string? Str(JsonObject obj, string key) => RowValues.Text(obj[key]);
}
