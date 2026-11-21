using MiniFab.Api.Agent;
using MiniFab.Api.Data;
using MiniFab.Api.Tools;
using Npgsql;

// Keys normally come from the environment (~/.bashrc). app/backend/.env (gitignored) is an optional fallback.
DotEnv.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));

var builder = WebApplication.CreateBuilder(args);

// LLM providers (ASU Voyager by default, OpenRouter optional); keys come from environment variables, e.g. ~/.bashrc.
var llm = builder.Configuration.GetSection("Llm").Get<LlmOptions>() ?? new LlmOptions();
llm.Resolve();
builder.Services.AddSingleton(llm);

var connectionString = Environment.GetEnvironmentVariable("MINIFAB_DB")
    ?? builder.Configuration.GetConnectionString("MiniFab")
    ?? throw new InvalidOperationException("No database connection string.");
builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<Db>();

builder.Services.AddHttpClient<LlmClient>(c => c.Timeout = TimeSpan.FromSeconds(180));

// The five tools from the proposal.
builder.Services.AddSingleton<Tool, GetDatabaseSchemaTool>();
builder.Services.AddSingleton<Tool, SearchExperimentsTool>();
builder.Services.AddSingleton<Tool, AnalyzeMachinePerformanceTool>();
builder.Services.AddSingleton<Tool, DetectBottlenecksTool>();
builder.Services.AddSingleton<Tool, VerifyResultTool>();
builder.Services.AddTransient<AgentRunner>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", async (Db db, LlmOptions options, CancellationToken ct) =>
{
    string database;
    try
    {
        var r = await db.QueryAsync("SELECT COUNT(*) FROM experiment", ct: ct);
        database = $"ok ({r.Rows[0][0]} experiments)";
    }
    catch (Exception e)
    {
        database = "error: " + e.Message;
    }
    return Results.Ok(new
    {
        database,
        defaultProvider = options.DefaultProvider,
        providers = options.Providers.Select(p => new
        {
            name = p.Key,
            label = p.Value.Label,
            apiKeyVariable = p.Value.ApiKeyVariable,
            apiKeyConfigured = p.Value.ApiKey is not null,
            defaultModel = p.Value.DefaultModel,
            reasoningEffort = p.Value.ReasoningEffort,
            models = p.Value.Models,
        }),
    });
});

app.MapPost("/api/chat", async (ChatRequest request, AgentRunner agent, LlmOptions llmOptions, CancellationToken ct) =>
{
    var turns = request.Messages?
        .Where(m => m.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(m.Content))
        .TakeLast(20)
        .ToList() ?? [];
    if (turns.Count == 0 || turns[^1].Role != "user")
        return Results.BadRequest(new { error = "The last message must be from the user." });

    LlmSelection selection;
    try
    {
        selection = llmOptions.Select(request.Provider, request.Model, request.ReasoningEffort);
    }
    catch (LlmSelectionException e)
    {
        return Results.BadRequest(new { error = e.Message });
    }

    try
    {
        return Results.Ok(await agent.RunAsync(turns, selection, ct));
    }
    catch (LlmException e)
    {
        return Results.Json(new { error = e.Message }, statusCode: StatusCodes.Status502BadGateway);
    }
});

// Development only: call one tool directly, without the LLM, e.g.
//   curl localhost:5080/api/tools/detect_bottlenecks -H 'Content-Type: application/json' -d '{"top_n":3}'
if (app.Environment.IsDevelopment())
{
    app.MapPost("/api/tools/{name}", async (string name, System.Text.Json.Nodes.JsonObject? args,
                                            IEnumerable<Tool> tools, CancellationToken ct) =>
    {
        var tool = tools.FirstOrDefault(t => t.Name == name);
        if (tool is null) return Results.NotFound(new { error = $"No tool '{name}'." });
        try
        {
            return Results.Ok(await tool.ExecuteAsync(args ?? [], ct));
        }
        catch (Exception e) when (e is ToolInputException or PostgresException)
        {
            return Results.BadRequest(new { error = e.Message });
        }
    });
}

app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Provider, Model and ReasoningEffort are optional; omitted values use appsettings.json.</summary>
public sealed record ChatRequest(List<ChatTurn>? Messages, string? Provider, string? Model, string? ReasoningEffort);

/// <summary>Reads KEY=VALUE lines into environment variables (existing variables win).</summary>
internal static class DotEnv
{
    public static void Load(string path)
    {
        if (!File.Exists(path)) return;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim().Trim('"', '\'');
            if (Environment.GetEnvironmentVariable(key) is null)
                Environment.SetEnvironmentVariable(key, value);
        }
    }
}
