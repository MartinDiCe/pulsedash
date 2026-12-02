using System.Text.Json.Nodes;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Bson.Serialization;
using ReportsDashboard.Domain.Exceptions;
using ReportsDashboard.Domain.Rules;

namespace ReportsDashboard.Infrastructure.DataSources;

/// <summary>
/// Consulta MongoDB de un reporte: base (opcional), colección, y búsqueda (filtro, proyección, orden, límite) o agregación.
/// Cada parte puede escribirse como en Compass/mongosh (<c>ISODate('…')</c>, <c>ObjectId('…')</c>, claves sin comillas,
/// comillas simples) o como JSON/Extended JSON. El lector solo admite literales y constructores BSON: nunca ejecuta código.
/// </summary>
public sealed record MongoQuerySpec(string Text, string? Database, string Collection, BsonDocument? Filter, BsonDocument? Projection,
    BsonDocument? Sort, int? Limit, BsonArray? Pipeline)
{
    private static readonly HashSet<string> Allowed = ["database", "collection", "filter", "projection", "sort", "limit", "pipeline"];
    private static readonly HashSet<string> Forbidden = ["$out", "$merge", "$where", "$function", "$accumulator"];

    public static MongoQuerySpec Parse(string? text)
    {
        var query = (text ?? "").Trim();
        BsonDocument spec;
        try { spec = BsonSerializer.Deserialize<BsonDocument>(query); }
        catch (Exception) { throw new DashboardValidationException("Elegí una colección y completá el filtro o el pipeline"); }
        if (!spec.TryGetValue("collection", out var collection) || !collection.IsString || collection.AsString.Trim().Length == 0)
            throw new DashboardValidationException("Elegí la colección de MongoDB");
        var database = SqlNames.ValidMongoDatabase(spec.TryGetValue("database", out var db) && !db.IsBsonNull ? db.ToString() : null);
        var unknown = spec.Names.Where(n => !Allowed.Contains(n)).ToList();
        if (unknown.Count > 0) throw new DashboardValidationException($"Claves no admitidas en la consulta MongoDB: {string.Join(", ", unknown)}");

        // The editor stores each part as text written like in Compass; older reports store them as documents.
        var filter = Document(spec, "filter", "El filtro");
        var projection = Document(spec, "projection", "La proyección");
        var sort = Document(spec, "sort", "El orden");
        BsonArray? pipeline = null;
        if (spec.TryGetValue("pipeline", out var rawPipeline) && !rawPipeline.IsBsonNull)
        {
            var value = rawPipeline.IsString ? (rawPipeline.AsString.Trim().Length == 0 ? null : ParsePart(rawPipeline.AsString, "El pipeline")) : rawPipeline;
            if (value is not null && !value.IsBsonArray) throw new DashboardValidationException("\"pipeline\" debe ser un arreglo de etapas");
            pipeline = value?.AsBsonArray;
        }
        int? limit = null;
        if (spec.TryGetValue("limit", out var rawLimit) && !rawLimit.IsBsonNull && rawLimit.ToString() is { Length: > 0 } limitText && limitText != "0")
        {
            if (!int.TryParse(limitText, out var parsed) || parsed < 0) throw new DashboardValidationException("El límite debe ser un número entero");
            limit = parsed;
        }
        if (pipeline is not null && (filter is not null || projection is not null || sort is not null || limit is not null))
            throw new DashboardValidationException("Usá \"pipeline\" o \"filter\"/\"projection\"/\"sort\"/\"limit\", no ambos");
        foreach (var part in new BsonValue?[] { filter, projection, sort, pipeline }) if (part is not null) AssertAllowed(part);
        return new MongoQuerySpec(query, database, collection.AsString.Trim(), filter, projection, sort, limit, pipeline);
    }

    private static BsonDocument? Document(BsonDocument spec, string key, string label)
    {
        if (!spec.TryGetValue(key, out var raw) || raw.IsBsonNull) return null;
        var value = raw.IsString ? (raw.AsString.Trim().Length == 0 ? null : ParsePart(raw.AsString, label)) : raw;
        if (value is null) return null;
        if (!value.IsBsonDocument) throw new DashboardValidationException($"\"{key}\" debe ser un documento {{ … }}");
        return value.AsBsonDocument;
    }

    private static BsonValue ParsePart(string text, string label)
    {
        try
        {
            using var reader = new JsonReader(text);
            var value = BsonSerializer.Deserialize<BsonValue>(reader);
            if (!reader.IsAtEndOfFile()) throw new FormatException();
            return value;
        }
        catch (Exception) { throw new DashboardValidationException($"{label} no tiene una sintaxis válida"); }
    }

    private static void AssertAllowed(BsonValue value)
    {
        if (value.IsBsonArray) { foreach (var item in value.AsBsonArray) AssertAllowed(item); return; }
        if (!value.IsBsonDocument) return;
        foreach (var element in value.AsBsonDocument)
        {
            if (Forbidden.Contains(element.Name)) throw new DashboardValidationException($"El operador {element.Name} no está permitido");
            AssertAllowed(element.Value);
        }
    }

    /// <summary>Documento como fila: ObjectId y fechas como texto, números como número, subdocumentos y arreglos como JSON.</summary>
    public static JsonObject ToRow(BsonDocument document)
    {
        var row = new JsonObject();
        foreach (var element in document) row[element.Name] = Plain(element.Value);
        return row;
    }

    private static JsonNode? Plain(BsonValue value) => value.BsonType switch
    {
        BsonType.Null or BsonType.Undefined => null,
        BsonType.Document or BsonType.Array => Nested(value)?.ToJsonString(),
        _ => Nested(value),
    };

    private static JsonNode? Nested(BsonValue value) => value.BsonType switch
    {
        BsonType.Null or BsonType.Undefined => null,
        BsonType.ObjectId => value.AsObjectId.ToString(),
        BsonType.DateTime => RowValues.Iso(value.AsBsonDateTime.ToUniversalTime()),
        BsonType.String => value.AsString,
        BsonType.Boolean => value.AsBoolean,
        BsonType.Int32 => value.AsInt32,
        BsonType.Int64 => value.AsInt64,
        BsonType.Double => double.IsFinite(value.AsDouble) ? value.AsDouble : null,
        BsonType.Decimal128 => Decimal128.ToDouble(value.AsDecimal128),
        BsonType.Document => new JsonObject(value.AsBsonDocument.Select(e => KeyValuePair.Create(e.Name, Nested(e.Value)))),
        BsonType.Array => new JsonArray(value.AsBsonArray.Select(Nested).ToArray()),
        _ => value.ToString(),
    };
}
