using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiniFab.Api.Data;
using MiniFab.Api.Tools;
using Npgsql;

namespace MiniFab.Api.Agent;

public sealed record ChatTurn(string Role, string Content);

/// <summary>One tool call the agent made, shown in the UI's "how I got this" panel.</summary>
public sealed record AgentStep(
    string Tool, JsonNode? Arguments, string? Summary, string? Sql, TableResult? Table, string? Error, long ElapsedMs);

public sealed record AgentReply(
    string Answer, IReadOnlyList<AgentStep> Steps, bool Verified, string Provider, string Model, string? ReasoningEffort);

/// <summary>
/// The agent loop from the proposal:
/// request → LLM → tool selection → tool execution (PostgreSQL) → result verification → LLM → user.
/// </summary>
public sealed class AgentRunner(LlmClient llm, IEnumerable<Tool> tools, LlmOptions options, ILogger<AgentRunner> log)
{
    private const int MaxRowsForModel = 60;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, Tool> _tools = tools.ToDictionary(t => t.Name);

    public async Task<AgentReply> RunAsync(IReadOnlyList<ChatTurn> history, LlmSelection selection, CancellationToken ct)
    {
        var messages = new JsonArray { Message("system", Prompts.System) };
        foreach (var turn in history)
            messages.Add(Message(turn.Role, turn.Content));

        var toolDefs = new JsonArray(_tools.Values.Select(t => (JsonNode)t.Definition()).ToArray());
        var steps = new List<AgentStep>();
        var verified = false;
        var askedToVerify = false;

        for (var round = 0; round < options.MaxToolRounds; round++)
        {
            var reply = await llm.CompleteAsync(selection, messages, toolDefs, ct);
            var calls = reply["tool_calls"] as JsonArray;

            if (calls is null || calls.Count == 0)
            {
                var answer = reply["content"]?.GetValue<string>()?.Trim() ?? "";
                // Proposal: results are verified before they reach the user. Enforce it once.
                var usedData = steps.Any(s => s.Tool is not ("get_database_schema" or "verify_result") && s.Error is null);
                if (usedData && !verified && !askedToVerify && round + 1 < options.MaxToolRounds)
                {
                    askedToVerify = true;
                    messages.Add(Message("assistant", answer));
                    messages.Add(Message("user", Prompts.VerifyNudge));
                    continue;
                }
                return Reply(answer);
            }

            // Echo the assistant turn (with its tool calls) back, as the API requires.
            var assistant = new JsonObject
            {
                ["role"] = "assistant",
                ["content"] = reply["content"]?.DeepClone() ?? "",
                ["tool_calls"] = calls.DeepClone(),
            };
            if (reply["reasoning_details"] is JsonNode reasoning)
                assistant["reasoning_details"] = reasoning.DeepClone();
            messages.Add(assistant);

            foreach (var call in calls.OfType<JsonObject>())
            {
                var step = await ExecuteAsync(call, ct);
                steps.Add(step.Step);
                if (step.Step.Tool == "verify_result" && step.Step.Error is null) verified = true;
                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = call["id"]?.GetValue<string>() ?? "",
                    ["content"] = step.ForModel,
                });
            }
        }

        return Reply("I could not finish within the tool-call limit. Try a narrower question (one experiment or one machine).");

        AgentReply Reply(string answer) =>
            new(answer, steps, verified, selection.ProviderLabel, selection.Model, selection.ReasoningEffort);
    }

    private async Task<(AgentStep Step, string ForModel)> ExecuteAsync(JsonObject call, CancellationToken ct)
    {
        var name = call["function"]?["name"]?.GetValue<string>() ?? "";
        var rawArgs = call["function"]?["arguments"]?.GetValue<string>() ?? "{}";
        var watch = Stopwatch.StartNew();

        JsonObject args;
        try
        {
            args = JsonNode.Parse(string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return Failed(name, null, $"Arguments were not valid JSON: {rawArgs}", watch);
        }

        if (!_tools.TryGetValue(name, out var tool))
            return Failed(name, args, $"Unknown tool '{name}'. Available: {string.Join(", ", _tools.Keys)}.", watch);

        try
        {
            var result = await tool.ExecuteAsync(args, ct);
            log.LogInformation("Tool {Tool} ran in {Ms} ms", name, watch.ElapsedMilliseconds);
            var step = new AgentStep(name, args, result.Summary, result.Sql, result.Table, null, watch.ElapsedMilliseconds);
            return (step, SerializeForModel(result));
        }
        catch (ToolInputException e)
        {
            return Failed(name, args, e.Message, watch);
        }
        catch (PostgresException e)
        {
            // Let the model see the database error so it can correct its SQL.
            return Failed(name, args, $"PostgreSQL error {e.SqlState}: {e.MessageText}", watch);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Any other tool failure (timeout, conversion) goes back to the model instead of failing the request.
            log.LogWarning(e, "Tool {Tool} failed", name);
            return Failed(name, args, $"Tool failed: {e.Message}", watch);
        }
    }

    private static (AgentStep, string) Failed(string name, JsonNode? args, string error, Stopwatch watch) =>
        (new AgentStep(name, args, null, null, null, error, watch.ElapsedMilliseconds),
         JsonSerializer.Serialize(new { error }, Json));

    private static string SerializeForModel(ToolResult r)
    {
        if (r.Extra is not null)
            return JsonSerializer.Serialize(new { summary = r.Summary, result = r.Extra }, Json);

        var table = r.Table!;
        var rows = table.Rows.Take(MaxRowsForModel).ToList();
        var truncated = table.Truncated || table.Rows.Count > rows.Count;
        return JsonSerializer.Serialize(new
        {
            summary = r.Summary,
            columns = table.Columns,
            rows,
            note = truncated ? $"Only the first {rows.Count} rows are shown." : null,
        }, Json);
    }

    private static JsonObject Message(string role, string content) => new() { ["role"] = role, ["content"] = content };
}
