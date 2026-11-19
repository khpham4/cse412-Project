using System.Text.Json.Nodes;
using MiniFab.Api.Data;
using NpgsqlTypes;

namespace MiniFab.Api.Tools;

/// <summary>Tool 2: find simulation runs by wafer input and results.</summary>
public sealed class SearchExperimentsTool(Db db) : Tool
{
    private static readonly Dictionary<string, string> WaferColumn = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pa"] = "pa_count", ["Pb"] = "pb_count", ["Tw"] = "tw_count",
    };

    private static readonly Dictionary<string, string> SortColumn = new()
    {
        ["experiment_id"] = "experiment_id",
        ["total_wafers"] = "total_wafers",
        ["makespan"] = "makespan",
        ["factory_throughput"] = "factory_throughput",
        ["factory_turnaround"] = "factory_turnaround",
    };

    public override string Name => "search_experiments";

    public override string Description =>
        "Finds simulation runs (experiments) by wafer input: how many product-A (Pa), product-B (Pb) and test (Tw) wafers "
        + "were fed in, which wafer types are present or absent, or a specific experiment_id. Returns each run's configuration "
        + "and factory-level results (makespan, throughput, turnaround, unprocessed jobs). With no criteria it lists all 18 runs.";

    public override JsonObject Parameters => Schema(new JsonObject
    {
        ["experiment_id"] = Prop("string", "Exact run id, e.g. '12-24-0-1417'."),
        ["include_wafer_types"] = new JsonObject
        {
            ["type"] = "array", ["items"] = Prop("string", "Wafer type", "Pa", "Pb", "Tw"),
            ["description"] = "Only runs that contain these wafer types.",
        },
        ["exclude_wafer_types"] = new JsonObject
        {
            ["type"] = "array", ["items"] = Prop("string", "Wafer type", "Pa", "Pb", "Tw"),
            ["description"] = "Only runs that contain none of these wafer types.",
        },
        ["pa_min"] = Prop("integer", "Minimum product-A wafers."),
        ["pa_max"] = Prop("integer", "Maximum product-A wafers."),
        ["pb_min"] = Prop("integer", "Minimum product-B wafers."),
        ["pb_max"] = Prop("integer", "Maximum product-B wafers."),
        ["tw_min"] = Prop("integer", "Minimum test wafers."),
        ["tw_max"] = Prop("integer", "Maximum test wafers."),
        ["total_min"] = Prop("integer", "Minimum total wafers."),
        ["total_max"] = Prop("integer", "Maximum total wafers."),
        ["sort_by"] = Prop("string", "Sort column (default experiment_id).", SortColumn.Keys.ToArray()),
        ["descending"] = Prop("boolean", "Sort largest first."),
    });

    public override async Task<ToolResult> ExecuteAsync(JsonObject args, CancellationToken ct)
    {
        var where = new List<string>();
        var ps = new List<SqlParam>();

        if (Str(args, "experiment_id") is { } id)
        {
            where.Add("experiment_id = @experiment_id");
            ps.Add(new("experiment_id", id, NpgsqlDbType.Text));
        }
        foreach (var w in StrList(args, "include_wafer_types"))
            where.Add($"{WaferColumnOf(w)} > 0");
        foreach (var w in StrList(args, "exclude_wafer_types"))
            where.Add($"{WaferColumnOf(w)} = 0");

        void Range(string key, string expr, string op)
        {
            if (Int(args, key) is not { } v) return;
            where.Add($"{expr} {op} @{key}");
            ps.Add(new(key, v, NpgsqlDbType.Integer));
        }
        Range("pa_min", "pa_count", ">="); Range("pa_max", "pa_count", "<=");
        Range("pb_min", "pb_count", ">="); Range("pb_max", "pb_count", "<=");
        Range("tw_min", "tw_count", ">="); Range("tw_max", "tw_count", "<=");
        Range("total_min", "pa_count + pb_count + tw_count", ">=");
        Range("total_max", "pa_count + pb_count + tw_count", "<=");

        var sort = SortColumn[OneOf(Str(args, "sort_by"), "experiment_id", SortColumn.Keys.ToArray())];
        var direction = Bool(args, "descending") ? "DESC" : "ASC";

        var sql = $"""
            SELECT experiment_id, pa_count, pb_count, tw_count,
                   pa_count + pb_count + tw_count         AS total_wafers,
                   ROUND(makespan::numeric, 1)            AS makespan,
                   ROUND(factory_throughput::numeric, 5)  AS factory_throughput,
                   ROUND(factory_turnaround::numeric, 1)  AS factory_turnaround,
                   unprocessed_jobs
            FROM experiment
            {(where.Count > 0 ? "WHERE " + string.Join("\n  AND ", where) : "")}
            ORDER BY {sort} {direction}, experiment_id
            """;
        var table = await db.QueryAsync(sql, ps, ct: ct);
        return new ToolResult($"{table.Rows.Count} matching experiment(s).", table, sql);
    }

    private static string WaferColumnOf(string waferType) =>
        WaferColumn.TryGetValue(waferType, out var col)
            ? col
            : throw new ToolInputException($"Unknown wafer type '{waferType}'. Use Pa, Pb or Tw.");
}
