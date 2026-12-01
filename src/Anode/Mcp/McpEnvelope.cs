using System.Text.Json;
using System.Text.Json.Nodes;
using Anode.Core.Util;

namespace Anode.Mcp;

internal static class McpEnvelope
{
    internal const string Version = "2026-07-28";
    private const string Prefix = "io.modelcontextprotocol/";
    private const string Protocol = Prefix + "protocolVersion", Capabilities = Prefix + "clientCapabilities",
        Client = Prefix + "clientInfo", Level = Prefix + "logLevel";
    private static readonly string[] Versions = ["2024-11-05", "2025-03-26", "2025-06-18", McpSession.LatestProtocol, Version];
    private static readonly JsonObject ServerInfo = new()
    {
        ["name"] = "anode", ["title"] = "Anode background Windows desktop",
        ["version"] = typeof(McpEnvelope).Assembly.GetName().Version?.ToString(3) ?? "unknown",
        ["description"] = AgentGuide.Description, ["websiteUrl"] = Links.Repository
    };
    private static readonly JsonObject ServerCapabilities = new() { ["tools"] = new JsonObject(), ["prompts"] = new JsonObject() };

    internal static bool IsLegacyVersion(string version) => version != Version && Versions.Contains(version);
    private static JsonArray SupportedVersions() => new(Versions.Select(v => (JsonNode?)v).ToArray());

    internal static JsonObject Initialize(string version) => new()
    {
        ["protocolVersion"] = version, ["capabilities"] = ServerCapabilities.DeepClone(),
        ["serverInfo"] = ServerInfo.DeepClone(), ["instructions"] = AgentGuide.Instructions
    };

    internal static JsonObject Discover() => new()
    {
        ["supportedVersions"] = SupportedVersions(), ["capabilities"] = ServerCapabilities.DeepClone(),
        ["instructions"] = AgentGuide.Instructions
    };

    internal static (bool Modern, string? ClientName, JsonObject? Error) Check(string method, JsonObject? parameters, JsonNode id)
    {
        var meta = parameters?["_meta"] as JsonObject;
        if (method == "initialize" || (method != "server/discover"
            && (meta is null || (!meta.ContainsKey(Protocol) && !meta.ContainsKey(Capabilities)))))
            return default;

        string? version = String(meta?[Protocol]);
        if (version is not null && !Versions.Contains(version))
        {
            var error = McpSession.Error(id, -32022, $"Unsupported protocol version: {version}");
            error["error"]!["data"] = new JsonObject { ["supported"] = SupportedVersions(), ["requested"] = version };
            return (false, null, error);
        }
        if (version is not null && IsLegacyVersion(version) && method != "server/discover") return default;

        var invalid = new List<string>();
        if (version is null) invalid.Add(Protocol);
        if (!ValidCapabilities(meta?[Capabilities])) invalid.Add(Capabilities);
        if (meta is not null)
        {
            if (!Optional(meta, Client, ValidClient)) invalid.Add(Client);
            if (!Optional(meta, Level, n => String(n) is "debug" or "info" or "notice" or "warning" or "error" or "critical" or "alert" or "emergency"))
                invalid.Add(Level);
            if (!Optional(meta, "progressToken", n => IsString(n) || (n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d))))
                invalid.Add("progressToken");
        }
        if (invalid.Count != 0)
            return (false, null, McpSession.Error(id, -32602, "request _meta is missing or has malformed required fields: " + string.Join(", ", invalid)));
        return (true, String(meta![Client]?["name"]), null);
    }

    private static string? String(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    private static bool IsString(JsonNode? n) => String(n) is not null;
    private static bool IsBool(JsonNode? n) => n?.GetValueKind() is JsonValueKind.True or JsonValueKind.False;
    private static bool IsObject(JsonNode? n) => n is JsonObject;
    private static bool ObjectMap(JsonNode? n) => n is JsonObject obj && obj.All(pair => IsObject(pair.Value));

    // Explicit null is malformed even for fields that the client may omit.
    private static bool Optional(JsonObject obj, string key, Func<JsonNode?, bool> valid) =>
        !obj.TryGetPropertyValue(key, out var value) || valid(value);

    private static bool ValidCapabilities(JsonNode? n) => n is JsonObject obj
        && Optional(obj, "experimental", ObjectMap) && Optional(obj, "extensions", ObjectMap)
        && Optional(obj, "roots", r => r is JsonObject roots && Optional(roots, "listChanged", IsBool))
        && Optional(obj, "sampling", s => s is JsonObject sampling && Optional(sampling, "context", IsObject) && Optional(sampling, "tools", IsObject))
        && Optional(obj, "elicitation", e => e is JsonObject elicitation && Optional(elicitation, "url", IsObject)
            && Optional(elicitation, "form", f => f is JsonObject form && Optional(form, "applyDefaults", IsBool)));

    private static bool ValidClient(JsonNode? n) => n is JsonObject obj && IsString(obj["name"]) && IsString(obj["version"])
        && Optional(obj, "title", IsString) && Optional(obj, "websiteUrl", IsString) && Optional(obj, "description", IsString)
        && Optional(obj, "icons", i => i is JsonArray icons && icons.All(ValidIcon));

    private static bool ValidIcon(JsonNode? n) => n is JsonObject obj && IsString(obj["src"])
        && Optional(obj, "mimeType", IsString) && Optional(obj, "sizes", s => s is JsonArray sizes && sizes.All(IsString))
        && Optional(obj, "theme", t => String(t) is "light" or "dark");

    internal static void Complete(string method, JsonObject result)
    {
        result["resultType"] = "complete";
        if (method is "server/discover" or "tools/list" or "prompts/list")
        {
            result["ttlMs"] = 0;
            result["cacheScope"] = "private";
        }
        var meta = result["_meta"] as JsonObject;
        if (meta is null) result["_meta"] = meta = new JsonObject();
        meta[Prefix + "serverInfo"] = method == "server/discover" ? ServerInfo.DeepClone() : new JsonObject
        {
            ["name"] = ServerInfo["name"]!.DeepClone(), ["version"] = ServerInfo["version"]!.DeepClone()
        };
    }
}
