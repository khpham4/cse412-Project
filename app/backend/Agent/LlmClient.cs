using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MiniFab.Api.Agent;

public sealed class LlmModel
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
}

/// <summary>One OpenAI-compatible endpoint (ASU Voyager, OpenRouter, ...).</summary>
public sealed class LlmProvider
{
    public string Label { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    /// <summary>Name of the environment variable holding the key, e.g. VOYAGER_API_KEY.</summary>
    public string ApiKeyVariable { get; set; } = "";
    public string DefaultModel { get; set; } = "";
    /// <summary>Optional: low | medium | high. Omitted from the request when empty.</summary>
    public string? ReasoningEffort { get; set; }
    /// <summary>Suggested models for the UI; any other model id can still be typed in.</summary>
    public List<LlmModel> Models { get; set; } = [];

    [JsonIgnore] public string? ApiKey { get; set; }
}

/// <summary>The provider + model + effort used for one chat request.</summary>
public sealed record LlmSelection(string Provider, string ProviderLabel, string BaseUrl, string? ApiKey,
                                  string ApiKeyVariable, string Model, string? ReasoningEffort);

public sealed class LlmSelectionException(string message) : Exception(message);

public sealed partial class LlmOptions
{
    private static readonly string[] Efforts = ["low", "medium", "high"];

    public string DefaultProvider { get; set; } = "voyager";
    public int MaxToolRounds { get; set; } = 10;
    public Dictionary<string, LlmProvider> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Read each provider's key from its environment variable (e.g. ~/.bashrc). Environment overrides:
    /// LLM_PROVIDER (default provider), LLM_MODEL (its default model), LLM_REASONING_EFFORT (all providers).
    /// </summary>
    public void Resolve()
    {
        DefaultProvider = Environment.GetEnvironmentVariable("LLM_PROVIDER") ?? DefaultProvider;
        if (!Providers.TryGetValue(DefaultProvider, out var defaultProvider))
            throw new InvalidOperationException(
                $"Unknown LLM provider '{DefaultProvider}'. Configured: {string.Join(", ", Providers.Keys)}.");
        if (Environment.GetEnvironmentVariable("LLM_MODEL") is { Length: > 0 } model)
            defaultProvider.DefaultModel = model;

        var effort = Environment.GetEnvironmentVariable("LLM_REASONING_EFFORT");
        foreach (var p in Providers.Values)
        {
            if (effort is not null) p.ReasoningEffort = effort;
            if (string.IsNullOrWhiteSpace(p.ReasoningEffort) || p.ReasoningEffort == "none") p.ReasoningEffort = null;
            var key = Environment.GetEnvironmentVariable(p.ApiKeyVariable)?.Trim();
            p.ApiKey = key is null || key.EndsWith("...") || key.Length < 20 ? null : key;   // ignore placeholders
        }
    }

    /// <summary>Validate what the UI asked for; anything left out falls back to the defaults.</summary>
    public LlmSelection Select(string? provider, string? model, string? effort)
    {
        var name = string.IsNullOrWhiteSpace(provider) ? DefaultProvider : provider.Trim();
        if (!Providers.TryGetValue(name, out var p))
            throw new LlmSelectionException($"Unknown provider '{name}'. Use one of: {string.Join(", ", Providers.Keys)}.");

        var modelId = string.IsNullOrWhiteSpace(model) ? p.DefaultModel : model.Trim();
        if (!ModelId().IsMatch(modelId))
            throw new LlmSelectionException($"'{modelId}' is not a valid model id.");

        string? reasoning = p.ReasoningEffort;
        if (!string.IsNullOrWhiteSpace(effort))
        {
            effort = effort.Trim().ToLowerInvariant();
            if (effort == "none") reasoning = null;
            else if (Efforts.Contains(effort)) reasoning = effort;
            else throw new LlmSelectionException("Reasoning effort must be low, medium, high or none.");
        }

        return new LlmSelection(Providers.Keys.First(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)),
                                p.Label, p.BaseUrl, p.ApiKey, p.ApiKeyVariable, modelId, reasoning);
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._:/\-]{0,119}$")]
    private static partial Regex ModelId();
}

public sealed class LlmException(string message) : Exception(message);

/// <summary>Minimal client for OpenAI-compatible chat completions with tool calling.</summary>
public sealed class LlmClient(HttpClient http, ILogger<LlmClient> log)
{
    public async Task<JsonObject> CompleteAsync(LlmSelection llm, JsonArray messages, JsonArray tools, CancellationToken ct)
    {
        if (llm.ApiKey is null)
            throw new LlmException(
                $"{llm.ApiKeyVariable} is not set, so {llm.ProviderLabel} cannot be used. Add `export {llm.ApiKeyVariable}=...` "
                + "to ~/.bashrc, run `source ~/.bashrc`, then restart the backend — or pick another provider.");

        var body = new JsonObject
        {
            ["model"] = llm.Model,
            ["messages"] = messages.DeepClone(),
            ["tools"] = tools.DeepClone(),
            ["tool_choice"] = "auto",
            ["temperature"] = 0.1,
        };
        if (llm.ReasoningEffort is not null)
            body["reasoning_effort"] = llm.ReasoningEffort;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{llm.BaseUrl.TrimEnd('/')}/chat/completions")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", llm.ApiKey);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new LlmException($"{llm.ProviderLabel} returned {(int)response.StatusCode} for model '{llm.Model}': {Shorten(text)}");

        var json = JsonNode.Parse(text) as JsonObject
            ?? throw new LlmException($"{llm.ProviderLabel} returned an empty response.");
        if (json["error"] is JsonNode error)
            throw new LlmException($"{llm.ProviderLabel} error: {Shorten(error.ToJsonString())}");

        var usage = json["usage"];
        log.LogInformation("LLM {Provider}/{Model}: {Ms} ms, prompt {Prompt} tokens, completion {Completion} tokens",
            llm.Provider, llm.Model, watch.ElapsedMilliseconds, usage?["prompt_tokens"], usage?["completion_tokens"]);

        return json["choices"]?[0]?["message"] as JsonObject
            ?? throw new LlmException($"{llm.ProviderLabel} response had no message: {Shorten(text)}");
    }

    private static string Shorten(string s) => s.Length <= 500 ? s : s[..500] + "…";
}
