using System.Text.Json.Nodes;
using ReportsDashboard.Domain.Entities;
using ReportsDashboard.Domain.Exceptions;
using ReportsDashboard.Domain.Rules;
using ReportsDashboard.Infrastructure.DataSources;

namespace ReportsDashboard.Tests;

public class SqlReadOnlyGuardTests
{
    [Theory]
    [InlineData("SELECT * FROM dbo.Orders")]
    [InlineData("-- DELETE FROM x\nSELECT 'Delete' AS Word")]
    [InlineData("DECLARE @t TABLE(id int); INSERT INTO @t VALUES(1); SELECT * FROM @t")]
    [InlineData("SELECT * INTO #tmp FROM dbo.Orders; UPDATE #tmp SET x = 1; SELECT * FROM #tmp")]
    [InlineData("EXEC dbo.ReportProc @From = '2026-01-01'")]
    [InlineData("SELECT [Delete] FROM dbo.Audit")]
    [InlineData("SELECT * FROM OPENQUERY(LNK, 'SELECT * FROM orders')")]
    public void Accepts_read_only_batches(string sql) => Assert.Equal(sql.Trim(), SqlReadOnlyGuard.Validate(sql));

    [Theory]
    [InlineData("DELETE FROM dbo.Orders", "DELETE")]
    [InlineData("UPDATE dbo.Orders SET x = 1", "UPDATE")]
    [InlineData("SELECT * INTO dbo.Copy FROM dbo.Orders", "INTO")]
    [InlineData("DROP VIEW dbo.v", "DROP VIEW")]
    [InlineData("GRANT SELECT ON x TO y", "GRANT")]
    [InlineData("USE master; SELECT 1", "USE")]
    [InlineData("SELECT * FROM dbo.Parameter", "Parameter")]
    [InlineData("SELECT * FROM OPENQUERY(LNK, 'DELETE FROM orders')", "remota")]
    [InlineData("SET NOCOUNT ON", "SELECT")]
    [InlineData("SELECT 'sin cerrar", "sin cerrar")]
    public void Rejects_writes_and_blocked_statements(string sql, string expected)
    {
        var error = Assert.Throws<DashboardValidationException>(() => SqlReadOnlyGuard.Validate(sql));
        Assert.Contains(expected, error.Message);
    }
}

public class CardEvaluatorTests
{
    private static List<JsonObject> Rows() =>
    [
        new() { ["State"] = "Open", ["Amount"] = 10, ["Date"] = "2026-12-01T10:00:00.000Z" },
        new() { ["State"] = "Open", ["Amount"] = "5", ["Date"] = "2026-11-01T10:00:00.000Z" },
        new() { ["State"] = "Closed", ["Amount"] = 7, ["Date"] = null },
        new() { ["State"] = null, ["Amount"] = null },
    ];

    [Fact]
    public void Groups_and_sums_like_the_front()
    {
        var cards = JsonNode.Parse("""[{"id":"a","title":"Por estado","operation":"sum","valueField":"Amount","groupField":"State"}]""")!.AsArray();
        var values = CardEvaluator.Summarize(Rows(), cards)[0]!["values"]!.AsArray();
        Assert.Equal(3, values.Count);
        Assert.Equal("Open", (string)values[0]!["label"]!);
        Assert.Equal(15d, (double)values[0]!["value"]!);
        Assert.Equal("(vacío)", (string)values[2]!["label"]!);
    }

    [Fact]
    public void Combines_filters_left_to_right()
    {
        var card = JsonNode.Parse("""{"filters":[{"field":"State","comparison":"eq","value":"open"},{"join":"or","field":"Amount","type":"integer","comparison":"gte","value":"7"}]}""")!.AsObject();
        Assert.Equal(3, Rows().Count(r => CardEvaluator.Matches(r, card)));
    }

    [Theory]
    [InlineData("date", "gte", "2026-11-15", 1)]
    [InlineData("auto", "like", "op%", 2)]
    [InlineData("auto", "exists", "", 3)]
    [InlineData("auto", "notExists", "", 1)]
    public void Compares_by_type(string type, string comparison, string value, int expected)
    {
        var field = type == "date" ? "Date" : "State";
        var card = new JsonObject { ["filters"] = new JsonArray(new JsonObject { ["field"] = field, ["type"] = type, ["comparison"] = comparison, ["value"] = value }) };
        Assert.Equal(expected, Rows().Count(r => CardEvaluator.Matches(r, card)));
    }

    [Fact]
    public void Table_cards_return_the_filtered_rows()
    {
        var cards = JsonNode.Parse("""[{"id":"t","title":"Tabla","type":"table","filters":[{"field":"State","comparison":"eq","value":"Open"}]}]""")!.AsArray();
        var result = CardEvaluator.Summarize(Rows(), cards)[0]!;
        Assert.Equal(2, (int)result["total"]!);
        Assert.Equal("table", (string)result["type"]!);
    }
}

public class JoinEngineTests
{
    private static JoinSpec Spec(string type = "left", string baseColumns = "[]") => JoinSpec.Parse(
        $$"""{"base":{"kind":"report","reportId":1},"lookup":{"kind":"report","reportId":2},"keys":[{"base":"InstanceID","lookup":"Id"}],"type":"{{type}}","columns":[],"baseColumns":{{baseColumns}}}""");

    private static readonly List<JsonObject> Orders =
    [
        new() { ["Order"] = "A", ["InstanceID"] = 1 },
        new() { ["Order"] = "B", ["InstanceID"] = " 2 " },
        new() { ["Order"] = "C", ["InstanceID"] = 9 },
    ];

    private static readonly List<JsonObject> Instances =
    [
        new() { ["Id"] = "1", ["Name"] = "Norte", ["Order"] = "x" },
        new() { ["Id"] = 2, ["Name"] = "Sur", ["Order"] = "y" },
    ];

    [Fact]
    public void Left_join_keeps_unmatched_rows_and_prefixes_collisions()
    {
        var (rows, info) = JoinEngine.Combine(Spec(), Orders, Instances, 100);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Norte", (string)rows[0]["Name"]!);
        Assert.Equal("y", (string)rows[1]["busqueda_Order"]!);
        Assert.Null(rows[2]["Name"]);
        Assert.Equal(new JoinInfo(3, 2, 2, 1, 0, 3), info);
    }

    [Fact]
    public void Inner_join_drops_unmatched_and_picks_base_columns()
    {
        var (rows, _) = JoinEngine.Combine(Spec("inner", """["Order"]"""), Orders, Instances, 100);
        Assert.Equal(2, rows.Count);
        Assert.Equal(["Order", "Name", "busqueda_Order"], rows[0].Select(p => p.Key));
    }

    [Fact]
    public void Rejects_results_over_the_limit() =>
        Assert.Throws<DashboardValidationException>(() => JoinEngine.Combine(Spec(), Orders, Instances, 2));

    [Fact]
    public void Normalized_text_is_stable() => Assert.Equal(Spec().ToText(), JoinSpec.Parse(Spec().ToText()).ToText());
}

public class ScheduleRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("off")]
    [InlineData("5m")]
    [InlineData("cron:0 8 * * 1-5")]
    public void Accepts_valid_schedules(string value) => Assert.Equal(value, ScheduleRules.Validate(value));

    [Theory]
    [InlineData("7m")]
    [InlineData("cron:0 8 * *")]
    [InlineData("cron:99 8 * * *")]
    public void Rejects_invalid_schedules(string value) => Assert.Throws<DashboardValidationException>(() => ScheduleRules.Validate(value));

    [Fact]
    public void Interval_is_due_after_its_minutes()
    {
        var report = new Report { Schedule = "5m", ScheduleAttemptAt = Now.AddMinutes(-4) };
        Assert.False(ScheduleRules.IsDue(report, Now));
        Assert.True(ScheduleRules.IsDue(report, Now.AddMinutes(1)));
    }

    [Fact]
    public void Cron_runs_in_Buenos_Aires_time()
    {
        // 12:00 in Buenos Aires is 15:00 UTC.
        var report = new Report { Schedule = "cron:0 12 * * *", ScheduleAttemptAt = Now.AddMinutes(-1) };
        Assert.True(ScheduleRules.IsDue(report, Now));
        report.ScheduleAttemptAt = Now;
        Assert.False(ScheduleRules.IsDue(report, Now.AddMinutes(1)));
    }
}

public class MongoQuerySpecTests
{
    [Fact]
    public void Reads_compass_syntax()
    {
        var spec = MongoQuerySpec.Parse("""{"collection":"Order","filter":"{OrderDate: {$gte: ISODate('2026-12-01T00:00:00.000Z')}, State: 'Open'}","limit":10}""");
        Assert.Equal("Order", spec.Collection);
        Assert.Equal(10, spec.Limit);
        Assert.True(spec.Filter!["OrderDate"]["$gte"].IsValidDateTime);
    }

    [Fact]
    public void Reads_a_pipeline_written_as_text()
    {
        var spec = MongoQuerySpec.Parse("""{"collection":"Order","pipeline":"[{$match:{State:'Open'}},{$group:{_id:'$InstanceID',n:{$sum:1}}}]"}""");
        Assert.Equal(2, spec.Pipeline!.Count);
    }

    [Theory]
    [InlineData("""{"collection":"Order","pipeline":"[{$out:'copy'}]"}""", "$out")]
    [InlineData("""{"collection":"Order","filter":"{$where:'1'}"}""", "$where")]
    [InlineData("""{"collection":"Order","database":"admin"}""", "admin")]
    [InlineData("""{"collection":"Order","filter":"{a: function(){}}"}""", "sintaxis")]
    [InlineData("""{"collection":"Order","drop":true}""", "drop")]
    public void Rejects_writes_and_code(string query, string expected)
    {
        var error = Assert.Throws<DashboardValidationException>(() => MongoQuerySpec.Parse(query));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void Converts_documents_to_plain_rows()
    {
        var doc = MongoDB.Bson.BsonDocument.Parse("{_id: ObjectId('65a1b2c3d4e5f60718293a4b'), At: ISODate('2026-12-01T10:00:00Z'), N: NumberLong(5), Sub: {a: 1}}");
        var row = MongoQuerySpec.ToRow(doc);
        Assert.Equal("65a1b2c3d4e5f60718293a4b", (string)row["_id"]!);
        Assert.Equal("2026-12-01T10:00:00.000Z", (string)row["At"]!);
        Assert.Equal(5L, (long)row["N"]!);
        Assert.Equal("""{"a":1}""", (string)row["Sub"]!);
    }
}
