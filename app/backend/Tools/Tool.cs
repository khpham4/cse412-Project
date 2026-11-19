using System.Text.Json.Nodes;
using MiniFab.Api.Data;

namespace MiniFab.Api.Tools;

/// <summary>
/// What a tool hands back. The model sees Summary + Table (+ Extra); the UI also
/// shows the exact SQL that ran, so every answer can be traced to a query.
/// </summary>
public sealed record ToolResult(string Summary, TableResult? Table = null, string? Sql = null, object? Extra = null);

/// <summary>Raised for bad tool input; the message goes back to the model so it can retry.</summary>
public sealed class ToolInputException(string message) : Exception(message);

public abstract class Tool
{
    public abstract string Name { get; }
    public abstract string Description { get; }
    /// <summary>JSON Schema of the arguments (OpenAI function-calling format).</summary>
    public abstract JsonObject Parameters { get; }
    public abstract Task<ToolResult> ExecuteAsync(JsonObject args, CancellationToken ct);

    public JsonObject Definition() => new()
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = Name,
            ["description"] = Description,
            ["parameters"] = Parameters.DeepClone(),
        },
    };

    // ---- argument helpers (models sometimes send numbers as strings) ----

    internal static string? Str(JsonObject args, string key)
    {
        var node = args[key];
        if (node is null) return null;
        var s = node is JsonValue v && v.TryGetValue<string>(out var text) ? text : node.ToJsonString();
        s = s.Trim();
        return s.Length == 0 ? null : s;
    }

    internal static int? Int(JsonObject args, string key)
    {
        var s = Str(args, key);
        if (s is null) return null;
        if (double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d)) return (int)d;
        throw new ToolInputException($"'{key}' must be a whole number, got '{s}'.");
    }

    internal static double? Num(JsonObject args, string key)
    {
        var s = Str(args, key);
        if (s is null) return null;
        if (double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d)) return d;
        throw new ToolInputException($"'{key}' must be a number, got '{s}'.");
    }

    internal static bool Bool(JsonObject args, string key)
    {
        var node = args[key];
        if (node is JsonValue v)
        {
            if (v.TryGetValue<bool>(out var b)) return b;
            if (v.TryGetValue<string>(out var s)) return s.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    internal static List<string> StrList(JsonObject args, string key) => args[key] switch
    {
        JsonArray a => a.Select(n => n?.ToString().Trim()).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!).ToList(),
        JsonValue v when v.TryGetValue<string>(out var s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
        _ => [],
    };

    protected static string OneOf(string? value, string fallback, params string[] allowed)
    {
        if (value is null) return fallback;
        var match = allowed.FirstOrDefault(a => a.Equals(value, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ToolInputException($"Unknown value '{value}'. Use one of: {string.Join(", ", allowed)}.");
    }

    protected static JsonObject Schema(JsonObject properties, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Length > 0) schema["required"] = new JsonArray(required.Select(r => (JsonNode)r!).ToArray());
        return schema;
    }

    protected static JsonObject Prop(string type, string description, params string[] enumValues)
    {
        var p = new JsonObject { ["type"] = type, ["description"] = description };
        if (enumValues.Length > 0) p["enum"] = new JsonArray(enumValues.Select(e => (JsonNode)e!).ToArray());
        return p;
    }
}
