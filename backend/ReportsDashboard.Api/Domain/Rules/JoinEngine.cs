using System.Text.Json;
using System.Text.Json.Nodes;
using ReportsDashboard.Domain.Exceptions;

namespace ReportsDashboard.Domain.Rules;

/// <summary>Un lado de un combinado: un reporte existente (su foto) o una consulta propia.</summary>
public sealed record JoinSide(string Kind, int? ReportId, string Source, string Query, string? SqlDatabase)
{
    public bool IsReport => Kind == "report";

    internal JsonObject ToJson() => IsReport
        ? new JsonObject { ["kind"] = "report", ["reportId"] = ReportId }
        : new JsonObject { ["kind"] = "query", ["source"] = Source, ["query"] = Query, ["sqlDatabase"] = SqlDatabase };
}

/// <summary>Par de campos de unión: base = búsqueda.</summary>
public sealed record JoinKey(string Base, string Lookup);

/// <summary>Configuración de un reporte combinado (origen <c>join</c>).</summary>
public sealed record JoinSpec(JoinSide Base, JoinSide Lookup, IReadOnlyList<JoinKey> Keys, string Type, IReadOnlyList<string> Columns,
    IReadOnlyList<string> BaseColumns, string Prefix, bool Refresh)
{
    public static readonly IReadOnlyDictionary<string, string> SideLabel = new Dictionary<string, string> { ["base"] = "el lado base", ["lookup"] = "el lado de búsqueda" };
    public static readonly IReadOnlyDictionary<string, string> SideOf = new Dictionary<string, string> { ["base"] = "del lado base", ["lookup"] = "del lado de búsqueda" };

    /// <summary>Texto normalizado que se guarda y se compara entre la vista previa y el reporte.</summary>
    public string ToText() => new JsonObject
    {
        ["base"] = Base.ToJson(), ["lookup"] = Lookup.ToJson(),
        ["keys"] = new JsonArray(Keys.Select(k => (JsonNode)new JsonObject { ["base"] = k.Base, ["lookup"] = k.Lookup }).ToArray()),
        ["type"] = Type,
        ["columns"] = new JsonArray(Columns.Select(c => (JsonNode)JsonValue.Create(c)).ToArray()),
        ["baseColumns"] = new JsonArray(BaseColumns.Select(c => (JsonNode)JsonValue.Create(c)).ToArray()),
        ["prefix"] = Prefix, ["refresh"] = Refresh,
    }.ToJsonString();

    /// <summary>
    /// Lee la configuración guardada. Acepta el formato anterior (<c>baseReportId</c>/<c>lookupReportId</c>).
    /// Solo valida la estructura: que los reportes existan y las consultas sean de solo lectura lo valida la aplicación.
    /// </summary>
    public static JoinSpec Parse(string? text)
    {
        JsonObject spec;
        try { spec = JsonNode.Parse(text ?? "") as JsonObject ?? throw new JsonException(); }
        catch (JsonException) { throw new DashboardValidationException("Completá los dos lados a combinar"); }
        var keys = (spec["keys"] as JsonArray ?? [])
            .Select(k => new JoinKey((RowValues.Text(k?["base"]) ?? "").Trim(), (RowValues.Text(k?["lookup"]) ?? "").Trim()))
            .Where(k => k.Base.Length > 0 && k.Lookup.Length > 0).ToList();
        var parsed = new JoinSpec(
            ParseSide(spec["base"], spec["baseReportId"], "base"), ParseSide(spec["lookup"], spec["lookupReportId"], "lookup"), keys,
            RowValues.Text(spec["type"]) == "inner" ? "inner" : "left", Texts(spec["columns"]), Texts(spec["baseColumns"]),
            new string((RowValues.Text(spec["prefix"]) ?? "").Take(40).ToArray()), RowValues.Text(spec["refresh"]) != "false");
        if (parsed.Base.IsReport && parsed.Lookup.IsReport && parsed.Base.ReportId == parsed.Lookup.ReportId)
            throw new DashboardValidationException("El reporte base y el de búsqueda tienen que ser distintos");
        if (keys.Count == 0) throw new DashboardValidationException("Indicá al menos un par de campos para unir (base = búsqueda)");
        return parsed;
    }

    private static List<string> Texts(JsonNode? node) =>
        (node as JsonArray ?? []).Select(RowValues.Text).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!).ToList();

    private static JoinSide ParseSide(JsonNode? raw, JsonNode? legacyReportId, string which)
    {
        if (raw is JsonObject side)
        {
            if (RowValues.Text(side["kind"]) == "query")
            {
                var source = RowValues.Text(side["source"]) == "mongo" ? "mongo" : "sql";
                var query = (RowValues.Text(side["query"]) ?? "").Trim();
                if (query.Length == 0) throw new DashboardValidationException($"Escribí la consulta {SideOf[which]}");
                var database = source == "sql" ? SqlNames.ValidDatabase(RowValues.Text(side["sqlDatabase"])) : null;
                return new JoinSide("query", null, source, query, database);
            }
            return new JoinSide("report", ReportIdOf(side["reportId"]), "", "", null);
        }
        var legacy = ReportIdOf(legacyReportId);
        if (legacy is null) throw new DashboardValidationException($"Completá {SideLabel[which]}");
        return new JoinSide("report", legacy, "", "", null);
    }

    private static int? ReportIdOf(JsonNode? node)
    {
        var value = RowValues.Number(node);
        return double.IsFinite(value) && value > 0 && value == Math.Floor(value) ? (int)value : null;
    }
}

/// <summary>Cuántas filas encontraron pareja: lo muestra la vista previa del combinado.</summary>
public sealed record JoinInfo(int BaseRows, int LookupRows, int Matched, int Unmatched, int DuplicatedKeys, int Rows);

/// <summary>
/// Une dos conjuntos de filas como un LEFT/INNER JOIN por uno o más pares de campos. Las claves se comparan como texto,
/// sin mayúsculas ni espacios en los extremos (<c>123</c> y <c>"123"</c> coinciden).
/// </summary>
public static class JoinEngine
{
    private const char Separator = '\u0001';

    public static (List<JsonObject> Rows, JoinInfo Info) Combine(JoinSpec spec, IReadOnlyList<JsonObject> baseRows, IReadOnlyList<JsonObject> lookupRows, int maxRows)
    {
        var index = new Dictionary<string, List<JsonObject>>();
        foreach (var row in lookupRows)
        {
            var key = KeyOf(spec.Keys.Select(k => Field(row, k.Lookup)));
            if (key.Replace(Separator.ToString(), "").Length == 0) continue;
            if (!index.TryGetValue(key, out var list)) index[key] = list = [];
            list.Add(row);
        }
        var lookupFields = lookupRows.Count > 0 ? lookupRows[0].Select(p => p.Key).ToList() : [];
        var keyFields = spec.Keys.Select(k => k.Lookup).ToHashSet();
        var columns = spec.Columns.Count > 0
            ? spec.Columns.Where(c => lookupRows.Count == 0 || lookupFields.Contains(c)).ToList()
            : lookupFields.Where(c => !keyFields.Contains(c)).ToList();
        // Base columns carried to the result: the chosen ones (join keys are used for matching even if not carried), or all.
        var allBaseFields = baseRows.Count > 0 ? baseRows[0].Select(p => p.Key).ToList() : [];
        var baseColumns = spec.BaseColumns.Count > 0 ? spec.BaseColumns.Where(c => baseRows.Count == 0 || allBaseFields.Contains(c)).ToList() : allBaseFields;
        var baseFields = baseColumns.ToHashSet();
        string OutName(string c) => spec.Prefix.Length > 0 ? spec.Prefix + c : baseFields.Contains(c) ? $"busqueda_{c}" : c;

        JsonObject PickBase(JsonObject row)
        {
            if (spec.BaseColumns.Count == 0) return (JsonObject)row.DeepClone();
            var picked = new JsonObject();
            foreach (var c in baseColumns) picked[c] = RowValues.Copy(row, c);
            return picked;
        }

        var rows = new List<JsonObject>();
        int matched = 0, unmatched = 0;
        foreach (var row in baseRows)
        {
            var hits = index.GetValueOrDefault(KeyOf(spec.Keys.Select(k => Field(row, k.Base))));
            if (hits is null)
            {
                unmatched++;
                if (spec.Type == "left")
                {
                    var output = PickBase(row);
                    foreach (var c in columns) output[OutName(c)] = null;
                    rows.Add(output);
                }
                continue;
            }
            matched++;
            foreach (var hit in hits)
            {
                var output = PickBase(row);
                foreach (var c in columns) output[OutName(c)] = RowValues.Copy(hit, c);
                rows.Add(output);
            }
            if (rows.Count > maxRows) break;
        }
        if (rows.Count > maxRows)
            throw new DashboardValidationException($"La combinación superó el límite de {maxRows} filas. Filtrá alguno de los reportes de origen.");
        var duplicated = index.Values.Count(list => list.Count > 1);
        return (rows, new JoinInfo(baseRows.Count, lookupRows.Count, matched, unmatched, duplicated, rows.Count));
    }

    private static JsonNode? Field(JsonObject row, string name) => row.TryGetPropertyValue(name, out var value) ? value : null;

    private static string KeyOf(IEnumerable<JsonNode?> values) =>
        string.Join(Separator, values.Select(v => (RowValues.Text(v) ?? "").Trim().ToLowerInvariant()));
}
