using System.Text.Json.Nodes;
using MiniFab.Api.Data;
using NpgsqlTypes;

namespace MiniFab.Api.Tools;

/// <summary>Tool 1: tables, columns, keys and what they mean, read from the PostgreSQL catalog.</summary>
public sealed class GetDatabaseSchemaTool(Db db) : Tool
{
    // What the catalog cannot tell the model: what each table means.
    private static readonly Dictionary<string, string> Meaning = new()
    {
        ["segment"] = "The 3 manufacturing areas: Diffusion, Implantation, Lithography.",
        ["experiment"] = "One simulation run (18 total). experiment_id = folder name 'Pa-Pb-Tw-lines', e.g. '6-0-0-235'. "
            + "pa/pb/tw_count = wafers of product A, product B and test wafers fed in. makespan = minute the last wafer left; "
            + "factory_throughput/turnaround/unprocessed_jobs = factory-level results.",
        ["component"] = "Anything that logs its state (25). component_id = CSV file name: letter(s) + stage digit, "
            + "e.g. 'a1' = machine A stage 1, 'ab1' = coordinator for machines A/B stage 1, 'trd1' = Diffusion transducer stage 1, "
            + "'tr' = factory transducer (no segment).",
        ["machine"] = "The 12 processing machines (a1,a2,b1,b2,c1,c2,d1,d2,e1,e2,f1,g1). Each serves two process steps step_a/step_b.",
        ["coordinator"] = "The 6 dispatchers (ab1,ab2,cd1,cd2,ee1,ee2) that queue wafers for one segment and stage.",
        ["transducer"] = "The 7 passive probes measuring throughput/turnaround (tr = whole factory, trd/tri/trl = a segment).",
        ["simulation_observation"] = "One row per component per simulation step (~316k). phase = state "
            + "(machines: idle, loading, busy_<step>, unloading, transporting, setup; coordinators: idle, active, sending, waiting). "
            + "sigma = time until the next internal event ('Infinity' = waiting for input). seq_no orders the steps; simulation_time repeats on zero-time steps.",
        ["machine_observation"] = "Machine-only measures for the same step: load/unload/transport/setup time, processing time and "
            + "completed-lot counts for the machine's two steps, machine_ready (1 = signalled ready), wafer_in/wafer_out = lot passing a port, e.g. 'Pb2 Pb1 Pb0'.",
        ["coordinator_observation"] = "Coordinator queue lengths for the same step: queue_a/queue_b = wafers waiting for step_a/step_b.",
        ["transducer_measurement"] = "Final throughput (wafers per minute) and turnaround (minutes) each transducer reported for each machine in each run.",
        ["machine_phase_interval"] = "VIEW: how long a machine stayed in each phase, capped at the run's makespan (start_time, duration).",
        ["machine_usage"] = "VIEW: per experiment and machine: observed_time, idle_time, idle_fraction (within the makespan).",
        ["part_of"] = "VIEW: Component Part-of Segment relationship (component_id, segment_name).",
    };

    public override string Name => "get_database_schema";

    public override string Description =>
        "Returns the database tables and views with their columns, data types, primary/foreign keys, check constraints and "
        + "what each table means. Call it before writing your own SQL for verify_result. Omit table_name to get every table.";

    public override JsonObject Parameters => Schema(new JsonObject
    {
        ["table_name"] = Prop("string", "Optional table or view name, e.g. 'experiment'. Omit for all tables."),
    });

    public override async Task<ToolResult> ExecuteAsync(JsonObject args, CancellationToken ct)
    {
        var table = Str(args, "table_name")?.ToLowerInvariant();
        if (table is not null && !Meaning.ContainsKey(table))
            throw new ToolInputException($"No table '{table}'. Tables: {string.Join(", ", Meaning.Keys)}.");

        const string columnsSql = """
            SELECT c.table_name,
                   CASE t.table_type WHEN 'VIEW' THEN 'view' ELSE 'table' END AS kind,
                   c.column_name, c.data_type, c.is_nullable
            FROM information_schema.columns c
            JOIN information_schema.tables t USING (table_schema, table_name)
            WHERE c.table_schema = 'public' AND (@table::text IS NULL OR c.table_name = @table)
            ORDER BY c.table_name, c.ordinal_position
            """;
        const string constraintsSql = """
            SELECT conrelid::regclass::text AS table_name,
                   CASE contype WHEN 'p' THEN 'primary key' WHEN 'f' THEN 'foreign key' ELSE 'check' END AS kind,
                   pg_get_constraintdef(oid) AS definition
            FROM pg_constraint
            WHERE connamespace = 'public'::regnamespace AND contype IN ('p', 'f', 'c')
              AND (@table::text IS NULL OR conrelid::regclass::text = @table)
            ORDER BY 1, contype DESC, 3
            """;
        SqlParam[] p = [new("table", table, NpgsqlDbType.Text)];
        var columns = await db.QueryAsync(columnsSql, p, maxRows: 500, ct: ct);
        var constraints = await db.QueryAsync(constraintsSql, p, maxRows: 500, ct: ct);

        var tables = columns.Rows
            .GroupBy(r => (string)r[0]!)
            .Select(g => new
            {
                name = g.Key,
                kind = (string)g.First()[1]!,
                meaning = Meaning.GetValueOrDefault(g.Key, ""),
                columns = g.Select(r => $"{r[2]} {r[3]}{((string)r[4]! == "NO" ? " not null" : "")}").ToList(),
                constraints = constraints.Rows.Where(c => (string)c[0]! == g.Key).Select(c => $"{c[1]}: {c[2]}").ToList(),
            })
            .ToList();

        var summary = table is null
            ? $"{tables.Count} tables and views in the minifab database."
            : $"Schema of {table}.";
        return new ToolResult(summary, columns, columnsSql + ";\n\n" + constraintsSql, new { tables });
    }
}
