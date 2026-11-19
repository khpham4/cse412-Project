using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MiniFab.Api.Data;

namespace MiniFab.Api.Tools;

/// <summary>
/// Tool 5: cross-checks a claim against the source records by running an
/// independent read-only SELECT the agent writes itself. Also the fallback for
/// questions the other tools do not cover.
/// </summary>
public sealed partial class VerifyResultTool(Db db) : Tool
{
    private const int MaxRows = 100;

    public override string Name => "verify_result";

    public override string Description =>
        "Verifies a result before you report it: runs ONE read-only PostgreSQL SELECT (or WITH ... SELECT) that you write "
        + "against the source tables, and returns the rows so you can compare them with your claim. Write the query independently "
        + "of the tool that produced the claim (e.g. recompute from simulation_observation, machine_usage or transducer_measurement). "
        + "Also use it for questions the other tools cannot answer. Data cannot be modified. At most 100 rows are returned.";

    public override JsonObject Parameters => Schema(new JsonObject
    {
        ["claim"] = Prop("string", "The statement being checked, e.g. 'd2 has the most idle time across all runs'."),
        ["sql"] = Prop("string", "A single SELECT statement. Use LIMIT for large results."),
    }, "claim", "sql");

    public override async Task<ToolResult> ExecuteAsync(JsonObject args, CancellationToken ct)
    {
        var claim = Str(args, "claim") ?? throw new ToolInputException("'claim' is required.");
        var sql = (Str(args, "sql") ?? throw new ToolInputException("'sql' is required.")).Trim().TrimEnd(';').Trim();

        if (!SelectStart().IsMatch(sql))
            throw new ToolInputException("Only a single SELECT or WITH ... SELECT statement is allowed.");
        if (sql.Contains(';'))
            throw new ToolInputException("Only one statement is allowed (remove the ';').");

        var table = await db.QueryAsync(sql, maxRows: MaxRows, ct: ct);
        var more = table.Truncated ? $" (first {MaxRows} shown)" : "";
        return new ToolResult(
            $"Ran the check query for: \"{claim}\". {table.Rows.Count} row(s){more}. Compare these rows with the claim; "
            + "say in the answer whether they agree.",
            table, sql);
    }

    [GeneratedRegex(@"^\s*(SELECT|WITH)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SelectStart();
}
