using MiniFab.Api.Agent;
using MiniFab.Api.Data;
using MiniFab.Api.Tools;
using Npgsql;

// Secrets live in app/backend/.env (gitignored); load it before configuration is built.
DotEnv.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));

var builder = WebApplication.CreateBuilder(args);

var openRouter = builder.Configuration.GetSection("OpenRouter").Get<OpenRouterOptions>() ?? new OpenRouterOptions();
openRouter.ApiKey = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY") ?? openRouter.ApiKey;
if (openRouter.ApiKey is { } key && (key.EndsWith("...") || key.Length < 20))
    openRouter.ApiKey = null;   // still the placeholder from .env.example
openRouter.Model = Environment.GetEnvironmentVariable("OPENROUTER_MODEL") ?? openRouter.Model;
builder.Services.AddSingleton(openRouter);

var connectionString = Environment.GetEnvironmentVariable("MINIFAB_DB")
    ?? builder.Configuration.GetConnectionString("MiniFab")
    ?? throw new InvalidOperationException("No database connection string.");
builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<Db>();

builder.Services.AddHttpClient<OpenRouterClient>(c => c.Timeout = TimeSpan.FromSeconds(120));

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

app.MapGet("/api/health", async (Db db, OpenRouterOptions options, CancellationToken ct) =>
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
    return Results.Ok(new { database, model = options.Model, apiKeyConfigured = !string.IsNullOrWhiteSpace(options.ApiKey) });
});

app.MapPost("/api/chat", async (ChatRequest request, AgentRunner agent, CancellationToken ct) =>
{
    var turns = request.Messages?
        .Where(m => m.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(m.Content))
        .TakeLast(20)
        .ToList() ?? [];
    if (turns.Count == 0 || turns[^1].Role != "user")
        return Results.BadRequest(new { error = "The last message must be from the user." });

    try
    {
        return Results.Ok(await agent.RunAsync(turns, ct));
    }
    catch (OpenRouterException e)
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

public sealed record ChatRequest(List<ChatTurn>? Messages);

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
