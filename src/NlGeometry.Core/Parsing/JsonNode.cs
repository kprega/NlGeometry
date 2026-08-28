namespace NlGeometry.Core.Parsing;

public abstract record JsonNode(TextSpan Span);

public sealed record JsonObject(IReadOnlyList<JsonProperty> Properties, TextSpan Span) : JsonNode(Span)
{
    // Last-value-wins lookup: if a duplicate key slipped through (flagged as
    // NLG104 by the parser), the later property is authoritative here too.
    public JsonNode? Get(string caseInsensitiveName) =>
        Properties.LastOrDefault(p => string.Equals(p.Name, caseInsensitiveName, System.StringComparison.OrdinalIgnoreCase))?.Value;
}

public sealed record JsonProperty(string Name, TextSpan NameSpan, JsonNode Value);

public sealed record JsonArray(IReadOnlyList<JsonNode> Items, TextSpan Span) : JsonNode(Span);

public sealed record JsonString(string Value, TextSpan Span) : JsonNode(Span);

public sealed record JsonNumber(double Value, TextSpan Span) : JsonNode(Span);

public sealed record JsonBool(bool Value, TextSpan Span) : JsonNode(Span);

public sealed record JsonNull(TextSpan Span) : JsonNode(Span);
