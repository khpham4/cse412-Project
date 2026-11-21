using System.Text.Json.Nodes;
using MiniFab.Api.Data;
using NpgsqlTypes;

namespace MiniFab.Api.Tools;

/// <summary>
/// Tool 3: idle time, utilization, processing time, throughput and turnaround
/// per machine, ranked. Time-based metrics come from machine phase intervals
/// (capped at each run's makespan); throughput/turnaround from the transducers.
/// </summary>
public sealed class AnalyzeMachinePerformanceTool(Db db) : Tool
{
    private static readonly string[] Metrics = ["idle_time", "utilization", "processing_time", "throughput", "turnaround"];

    public override string Name => "analyze_machine_performance";

    public override string Description =>
        "Ranks machines by a performance metric. idle_time = minutes spent idle (and idle %), utilization = % of time not idle, "
        + "runs_over_90pct_idle = in how many runs the machine was idle for more than 90% of the time (\"consistently idle\"), "
        + "processing_time = minutes in busy_<step> phases, throughput = wafers per minute (transducer), turnaround = minutes per wafer (transducer). "
        + "Time metrics are measured from the start of each run to its makespan (when the last wafer left), and can be limited to a "
        + "simulation-time window. Results are aggregated over the selected runs unless per_experiment is true.";

    public override JsonObject Parameters
    {
        get
        {
            var props = MachineScope.Properties(withTimeRange: true);
            props["metric"] = Prop("string", "What to measure and rank by.", Metrics);
            props["per_experiment"] = Prop("boolean", "One row per machine per run instead of aggregating over runs.");
            props["order"] = Prop("string", "Ranking direction. Default: highest first, except throughput (lowest first).", "highest_first", "lowest_first");
            props["limit"] = Prop("integer", "Max rows (default 12, max 100).");
            return Schema(props, "metric");
        }
    }

    public override async Task<ToolResult> ExecuteAsync(JsonObject args, CancellationToken ct)
    {
        var metric = OneOf(Str(args, "metric"), "", Metrics);
        var scope = MachineScope.From(args);
        var perRun = Bool(args, "per_experiment");
        var lowestFirst = OneOf(Str(args, "order"), metric == "throughput" ? "lowest_first" : "highest_first",
                                "highest_first", "lowest_first") == "lowest_first";
        var limit = Math.Clamp(Int(args, "limit") ?? 12, 1, 100);

        var ps = new List<SqlParam> { new("limit", limit, NpgsqlDbType.Integer) };
        var sql = metric is "throughput" or "turnaround"
            ? TransducerSql(metric, scope, perRun, lowestFirst, ps)
            : TimeSql(metric, scope, perRun, lowestFirst, ps);

        var table = await db.QueryAsync(sql, ps, ct: ct);
        var note = metric is "throughput" or "turnaround" && scope.HasTimeRange
            ? " Time range ignored: transducers report one final value per run."
            : "";
        return new ToolResult(
            $"{metric} for {scope.Describe()}, {(perRun ? "per run" : "aggregated over runs")}, {table.Rows.Count} row(s).{note}",
            table, sql);
    }

    private static string TimeSql(string metric, MachineScope scope, bool perRun, bool lowestFirst, List<SqlParam> ps)
    {
        scope.AddTimeParams(ps);
        var where = MachineScope.Where(scope.Conditions("i.experiment_id", "i.machine_id", "c", ps));
        var orderCol = metric switch
        {
            "idle_time" => "idle_time",
            "utilization" => "avg_utilization_pct",
            _ => "processing_time",
        };
        var runCols = perRun ? "experiment_id, " : "";
        return $"""
            WITH clipped AS (   -- phase intervals cut to the requested time window
                SELECT i.experiment_id, i.machine_id, c.segment_name, c.stage_no, i.phase,
                       GREATEST(LEAST(i.start_time + i.duration, @end_time)
                                - GREATEST(i.start_time, @start_time), 0) AS dur
                FROM machine_phase_interval i
                JOIN component c ON c.component_id = i.machine_id
                {where}
            ),
            per_run AS (
                SELECT experiment_id, machine_id, segment_name, stage_no,
                       SUM(dur)                                                       AS observed,
                       COALESCE(SUM(dur) FILTER (WHERE phase = 'idle'), 0)             AS idle,
                       COALESCE(SUM(dur) FILTER (WHERE phase LIKE 'busy%'), 0)         AS processing,
                       COALESCE(SUM(dur) FILTER (WHERE phase IN ('loading', 'unloading')), 0) AS handling,
                       COALESCE(SUM(dur) FILTER (WHERE phase = 'transporting'), 0)     AS transport,
                       COALESCE(SUM(dur) FILTER (WHERE phase = 'setup'), 0)            AS setup
                FROM clipped
                GROUP BY experiment_id, machine_id, segment_name, stage_no
                HAVING SUM(dur) > 0
            )
            SELECT {runCols}machine_id, segment_name, stage_no,
                   COUNT(*)                                                AS experiments,
                   ROUND(SUM(observed)::numeric, 1)                        AS observed_time,
                   ROUND(SUM(idle)::numeric, 1)                            AS idle_time,
                   ROUND(AVG(idle / observed)::numeric * 100, 1)           AS avg_idle_pct,
                   COUNT(*) FILTER (WHERE idle / observed > 0.90)          AS runs_over_90pct_idle,
                   ROUND(AVG(1 - idle / observed)::numeric * 100, 1)       AS avg_utilization_pct,
                   ROUND(SUM(processing)::numeric, 1)                      AS processing_time,
                   ROUND(AVG(processing / observed)::numeric * 100, 1)     AS avg_processing_pct,
                   ROUND(SUM(handling)::numeric, 1)                        AS load_unload_time,
                   ROUND(SUM(transport)::numeric, 1)                       AS transport_time,
                   ROUND(SUM(setup)::numeric, 1)                           AS setup_time
            FROM per_run
            GROUP BY {runCols}machine_id, segment_name, stage_no
            ORDER BY {orderCol} {(lowestFirst ? "ASC" : "DESC")}, {runCols}machine_id
            LIMIT @limit
            """;
    }

    private static string TransducerSql(string metric, MachineScope scope, bool perRun, bool lowestFirst, List<SqlParam> ps)
    {
        var where = MachineScope.Where(scope.Conditions("t.experiment_id", "t.machine_id", "c", ps));
        var orderCol = metric == "throughput" ? "avg_throughput" : "avg_turnaround";
        var runCols = perRun ? "t.experiment_id, " : "";
        return $"""
            SELECT {runCols}t.machine_id, c.segment_name, c.stage_no,
                   COUNT(*)                             AS experiments,
                   ROUND(AVG(t.throughput)::numeric, 5) AS avg_throughput,
                   ROUND(MIN(t.throughput)::numeric, 5) AS min_throughput,
                   ROUND(MAX(t.throughput)::numeric, 5) AS max_throughput,
                   ROUND(AVG(t.turnaround)::numeric, 1) AS avg_turnaround
            FROM transducer_measurement t
            JOIN component c ON c.component_id = t.machine_id
            {where}
            GROUP BY {runCols}t.machine_id, c.segment_name, c.stage_no
            ORDER BY {orderCol} {(lowestFirst ? "ASC" : "DESC")}, {runCols}t.machine_id
            LIMIT @limit
            """;
    }
}
