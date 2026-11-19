using System.Text.Json.Nodes;
using MiniFab.Api.Data;
using NpgsqlTypes;

namespace MiniFab.Api.Tools;

/// <summary>
/// Tool 4: a bottleneck is a machine that is busy most of the time AND has
/// wafers piling up in front of it. Combines machine utilization with the
/// time-weighted queue of the coordinator feeding it (same segment and stage).
/// </summary>
public sealed class DetectBottlenecksTool(Db db) : Tool
{
    public override string Name => "detect_bottlenecks";

    public override string Description =>
        "Ranks machines most likely to be bottlenecks. For each machine: utilization % (time not idle, up to the makespan), "
        + "the time-weighted average and maximum number of wafers queued at the coordinator feeding it (same segment and stage), "
        + "and its average throughput. bottleneck_score = utilization × (1 + average queue). Can be limited to one run or a simulation-time window.";

    public override JsonObject Parameters
    {
        get
        {
            var props = MachineScope.Properties(withTimeRange: true);
            props["top_n"] = Prop("integer", "How many machines to return (default 5, max 12).");
            return Schema(props);
        }
    }

    public override async Task<ToolResult> ExecuteAsync(JsonObject args, CancellationToken ct)
    {
        var scope = MachineScope.From(args);
        var topN = Math.Clamp(Int(args, "top_n") ?? 5, 1, 12);
        var ps = new List<SqlParam> { new("top_n", topN, NpgsqlDbType.Integer) };
        scope.AddTimeParams(ps);

        var machineWhere = MachineScope.Where(scope.Conditions("i.experiment_id", "i.machine_id", "c", ps));
        var runFilter = scope.ExperimentId is null ? "" : "AND o.experiment_id = @experiment_id";
        var tpFilter = scope.ExperimentId is null ? "" : "WHERE experiment_id = @experiment_id";

        var sql = $"""
            WITH clipped AS (
                SELECT i.experiment_id, i.machine_id, c.segment_name, c.stage_no, i.phase,
                       GREATEST(LEAST(i.start_time + i.duration, @end_time)
                                - GREATEST(i.start_time, @start_time), 0) AS dur
                FROM machine_phase_interval i
                JOIN component c ON c.component_id = i.machine_id
                {machineWhere}
            ),
            busy AS (   -- utilization per machine, averaged over runs
                SELECT machine_id, segment_name, stage_no, COUNT(*) AS experiments, AVG(util) AS util
                FROM (SELECT experiment_id, machine_id, segment_name, stage_no,
                             1 - COALESCE(SUM(dur) FILTER (WHERE phase = 'idle'), 0) / SUM(dur) AS util
                      FROM clipped
                      GROUP BY experiment_id, machine_id, segment_name, stage_no
                      HAVING SUM(dur) > 0) per_run
                GROUP BY machine_id, segment_name, stage_no
            ),
            queue_steps AS (   -- how long each coordinator queue state lasted
                SELECT o.experiment_id, o.component_id, o.seq_no,
                       GREATEST(LEAST(COALESCE(LEAD(o.simulation_time) OVER w, e.makespan), e.makespan, @end_time)
                                - GREATEST(o.simulation_time, @start_time), 0) AS dur
                FROM simulation_observation o
                JOIN coordinator k ON k.component_id = o.component_id
                JOIN experiment  e ON e.experiment_id = o.experiment_id
                WHERE o.simulation_time IS NOT NULL {runFilter}
                WINDOW w AS (PARTITION BY o.experiment_id, o.component_id ORDER BY o.seq_no)
            ),
            queue AS (
                SELECT c.segment_name, c.stage_no,
                       SUM((q.queue_a + q.queue_b) * s.dur) / NULLIF(SUM(s.dur), 0) AS avg_queue,
                       MAX(q.queue_a + q.queue_b) FILTER (WHERE s.dur > 0)           AS max_queue
                FROM queue_steps s
                JOIN coordinator_observation q USING (experiment_id, component_id, seq_no)
                JOIN component c ON c.component_id = s.component_id
                GROUP BY c.segment_name, c.stage_no
            ),
            throughput AS (
                SELECT machine_id, AVG(throughput) AS avg_throughput
                FROM transducer_measurement {tpFilter}
                GROUP BY machine_id
            )
            SELECT b.machine_id, b.segment_name, b.stage_no, b.experiments,
                   ROUND(b.util::numeric * 100, 1)                              AS avg_utilization_pct,
                   ROUND(COALESCE(q.avg_queue, 0)::numeric, 2)                  AS avg_queue_wafers,
                   COALESCE(q.max_queue, 0)                                     AS max_queue_wafers,
                   ROUND(t.avg_throughput::numeric, 5)                          AS avg_throughput,
                   ROUND((b.util * (1 + COALESCE(q.avg_queue, 0)))::numeric, 3) AS bottleneck_score
            FROM busy b
            LEFT JOIN queue q      ON q.segment_name = b.segment_name AND q.stage_no = b.stage_no
            LEFT JOIN throughput t ON t.machine_id = b.machine_id
            ORDER BY bottleneck_score DESC, b.machine_id
            LIMIT @top_n
            """;

        var table = await db.QueryAsync(sql, ps, ct: ct);
        return new ToolResult(
            $"Top {table.Rows.Count} bottleneck candidates for {scope.Describe()} (bottleneck_score = utilization × (1 + avg queue)).",
            table, sql);
    }
}
