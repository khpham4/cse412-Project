using System.Text.Json.Nodes;
using MiniFab.Api.Data;
using NpgsqlTypes;

namespace MiniFab.Api.Tools;

/// <summary>
/// The filters shared by the analysis tools: which runs, which machines, and
/// which slice of simulation time. Builds parameterized WHERE clauses.
/// </summary>
public sealed class MachineScope
{
    private static readonly string[] Segments = ["Diffusion", "Implantation", "Lithography"];

    public string? ExperimentId { get; private init; }
    public List<string> MachineIds { get; private init; } = [];
    public string? Segment { get; private init; }
    public int? Stage { get; private init; }
    public double StartTime { get; private init; }
    public double EndTime { get; private init; } = double.PositiveInfinity;

    public static JsonObject Properties(bool withTimeRange)
    {
        var props = new JsonObject
        {
            ["experiment_id"] = new JsonObject { ["type"] = "string", ["description"] = "Limit to one run, e.g. '6-0-0-235'. Omit for all 18 runs." },
            ["machine_ids"] = new JsonObject
            {
                ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" },
                ["description"] = "Limit to these machines, e.g. ['d1','d2']. Valid: a1,a2,b1,b2,c1,c2,d1,d2,e1,e2,f1,g1.",
            },
            ["segment"] = new JsonObject
            {
                ["type"] = "string", ["enum"] = new JsonArray(Segments.Select(s => (JsonNode)s!).ToArray()),
                ["description"] = "Limit to one segment.",
            },
            ["stage_no"] = new JsonObject { ["type"] = "integer", ["enum"] = new JsonArray(1, 2), ["description"] = "Limit to stage 1 or 2." },
        };
        if (withTimeRange)
        {
            props["start_time"] = new JsonObject { ["type"] = "number", ["description"] = "Only count simulation time from this minute on." };
            props["end_time"] = new JsonObject { ["type"] = "number", ["description"] = "Only count simulation time up to this minute." };
        }
        return props;
    }

    public static MachineScope From(JsonObject args)
    {
        var segment = Tool.Str(args, "segment");
        if (segment is not null)
            segment = Segments.FirstOrDefault(s => s.Equals(segment, StringComparison.OrdinalIgnoreCase))
                ?? throw new ToolInputException($"Unknown segment '{segment}'. Use Diffusion, Implantation or Lithography.");
        var stage = Tool.Int(args, "stage_no");
        if (stage is not null and not (1 or 2)) throw new ToolInputException("stage_no must be 1 or 2.");
        var start = Tool.Num(args, "start_time") ?? 0;
        var end = Tool.Num(args, "end_time") ?? double.PositiveInfinity;
        if (end <= start) throw new ToolInputException("end_time must be greater than start_time.");

        return new MachineScope
        {
            ExperimentId = Tool.Str(args, "experiment_id"),
            MachineIds = Tool.StrList(args, "machine_ids").Select(m => m.ToLowerInvariant()).ToList(),
            Segment = segment,
            Stage = stage,
            StartTime = start,
            EndTime = end,
        };
    }

    public bool HasTimeRange => StartTime > 0 || !double.IsPositiveInfinity(EndTime);

    /// <summary>WHERE conditions for a query over machines.</summary>
    /// <param name="experimentCol">Column holding the experiment id.</param>
    /// <param name="machineCol">Column holding the machine id.</param>
    /// <param name="componentAlias">Alias of the joined component table (segment/stage filters).</param>
    public List<string> Conditions(string experimentCol, string machineCol, string componentAlias, List<SqlParam> ps)
    {
        var where = new List<string>();
        if (ExperimentId is not null)
        {
            where.Add($"{experimentCol} = @experiment_id");
            ps.Add(new("experiment_id", ExperimentId, NpgsqlDbType.Text));
        }
        if (MachineIds.Count > 0)
        {
            where.Add($"{machineCol} = ANY(@machine_ids)");
            ps.Add(new("machine_ids", MachineIds.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text));
        }
        if (Segment is not null)
        {
            where.Add($"{componentAlias}.segment_name = @segment");
            ps.Add(new("segment", Segment, NpgsqlDbType.Text));
        }
        if (Stage is not null)
        {
            where.Add($"{componentAlias}.stage_no = @stage_no");
            ps.Add(new("stage_no", (short)Stage, NpgsqlDbType.Smallint));
        }
        return where;
    }

    public void AddTimeParams(List<SqlParam> ps)
    {
        ps.Add(new("start_time", StartTime, NpgsqlDbType.Double));
        ps.Add(new("end_time", EndTime, NpgsqlDbType.Double));
    }

    public static string Where(List<string> conditions, string keyword = "WHERE") =>
        conditions.Count == 0 ? "" : $"{keyword} " + string.Join("\n  AND ", conditions);

    public string Describe()
    {
        var parts = new List<string>();
        parts.Add(ExperimentId is null ? "all experiments" : $"experiment {ExperimentId}");
        if (MachineIds.Count > 0) parts.Add("machines " + string.Join(", ", MachineIds));
        if (Segment is not null) parts.Add(Segment);
        if (Stage is not null) parts.Add($"stage {Stage}");
        if (HasTimeRange) parts.Add($"time {StartTime}–{(double.IsPositiveInfinity(EndTime) ? "end" : EndTime)}");
        return string.Join(", ", parts);
    }
}
