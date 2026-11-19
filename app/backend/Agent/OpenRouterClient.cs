using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace MiniFab.Api.Agent;

public sealed class OpenRouterOptions
{
    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1";
    public string Model { get; set; } = "deepseek/deepseek-v4.1-flash-1017";
    public string? ApiKey { get; set; }
    public int MaxToolRounds { get; set; } = 10;
}

public sealed class OpenRouterException(string message) : Exception(message);

/// <summary>Minimal client for OpenRouter's OpenAI-compatible chat completions with tool calling.</summary>
public sealed class OpenRouterClient(HttpClient http, OpenRouterOptions options)
{
    public string Model => options.Model;

    public async Task<JsonObject> CompleteAsync(JsonArray messages, JsonArray tools, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
            throw new OpenRouterException("OPENROUTER_API_KEY is not set. Put it in app/backend/.env (see .env.example).");

        var body = new JsonObject
        {
            ["model"] = options.Model,
            ["messages"] = messages.DeepClone(),
            ["tools"] = tools.DeepClone(),
            ["tool_choice"] = "auto",
            ["temperature"] = 0.1,
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl.TrimEnd('/')}/chat/completions")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        request.Headers.Add("X-Title", "MiniFab Agent (CSE 412)");

        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new OpenRouterException($"OpenRouter returned {(int)response.StatusCode}: {Shorten(text)}");

        var json = JsonNode.Parse(text) as JsonObject
            ?? throw new OpenRouterException("OpenRouter returned an empty response.");
        if (json["error"] is JsonNode error)
            throw new OpenRouterException($"OpenRouter error: {Shorten(error.ToJsonString())}");

        return json["choices"]?[0]?["message"] as JsonObject
            ?? throw new OpenRouterException($"OpenRouter response had no message: {Shorten(text)}");
    }

    private static string Shorten(string s) => s.Length <= 500 ? s : s[..500] + "…";
}
