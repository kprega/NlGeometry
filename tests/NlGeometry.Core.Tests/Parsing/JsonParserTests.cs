using NlGeometry.Core.Parsing;
using Xunit;

namespace NlGeometry.Core.Tests.Parsing;

public class JsonParserTests
{
    [Fact]
    public void Parse_SimpleObject_ProducesTreeWithCaseInsensitiveGetAndCorrectSpans()
    {
        string text = "{\"type\":\"box\",\"count\":3}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;

        var typeNode = Assert.IsType<JsonString>(root.Get("type"));
        Assert.Equal("box", typeNode.Value);

        var typeNodeCaseInsensitive = Assert.IsType<JsonString>(root.Get("TYPE"));
        Assert.Same(typeNode, typeNodeCaseInsensitive);

        var countNode = Assert.IsType<JsonNumber>(root.Get("count"));
        Assert.Equal(3, countNode.Value);

        // Root object starts at the very first character of the text.
        Assert.Equal(1, root.Span.StartLine);
        Assert.Equal(1, root.Span.StartCol);
        Assert.Equal(1, root.Span.EndLine);

        // Each nested node carries its own position rather than inheriting
        // the parent's span (exact end-column convention is Task 4's to
        // define, so we only assert that positions strictly advance).
        Assert.True(typeNode.Span.StartCol > root.Span.StartCol);
        Assert.True(countNode.Span.StartCol > typeNode.Span.StartCol);

        Assert.Null(root.Get("missing"));
    }

    [Fact]
    public void Parse_JsonWrappedInMarkdownFenceAndProse_StripsWrapperAndKeepsSpansRelativeToOriginalText()
    {
        string text =
            "Sure, here is the scene:\n" +
            "```json\n" +
            "{\n" +
            "  \"type\": \"sphere\"\n" +
            "}\n" +
            "```\n" +
            "Let me know if you want changes.";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;

        // The '{' that opens the object is on line 3 of the ORIGINAL text.
        Assert.Equal(3, root.Span.StartLine);
        Assert.Equal(1, root.Span.StartCol);

        var typeNode = Assert.IsType<JsonString>(root.Get("type"));
        Assert.Equal("sphere", typeNode.Value);
        // The value sits on line 4 of the original text, not line 2 of the
        // fenced snippet in isolation.
        Assert.Equal(4, typeNode.Span.StartLine);

        // The closing '}' is on line 5 of the original text.
        Assert.Equal(5, root.Span.EndLine);
    }

    [Fact]
    public void Parse_TextWithNoJsonObject_ReturnsNoJsonFoundDiagnostic()
    {
        string text = "Sorry, I cannot help with that request.";

        var result = JsonParser.Parse(text);

        Assert.False(result.IsSuccess);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG105", diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(DiagnosticCategory.Syntactic, diagnostic.Category);
    }

    [Fact]
    public void Parse_TrailingCommasInObjectsAndArrays_AreTolerated()
    {
        string text = "{\"colors\": [\"red\", \"green\",], \"count\": 2,}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        var colors = Assert.IsType<JsonArray>(result.Value.Get("colors"));
        Assert.Equal(2, colors.Items.Count);
        Assert.Equal("red", Assert.IsType<JsonString>(colors.Items[0]).Value);
        Assert.Equal("green", Assert.IsType<JsonString>(colors.Items[1]).Value);

        var count = Assert.IsType<JsonNumber>(result.Value.Get("count"));
        Assert.Equal(2, count.Value);
    }

    [Fact]
    public void Parse_DuplicateKey_KeepsLastValueAndReportsWarning()
    {
        string text = "{\"radius\": 1, \"radius\": 2}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        var radius = Assert.IsType<JsonNumber>(result.Value.Get("radius"));
        Assert.Equal(2, radius.Value);

        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG104", warning.Code);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(DiagnosticCategory.Syntactic, warning.Category);
    }

    [Fact]
    public void Parse_NumberFollowedByUnitWord_ReturnsFieldPathDiagnostic()
    {
        string text = "{\"objects\": [{\"dimensions\": {\"radius\": 5 units}}]}";

        var result = JsonParser.Parse(text);

        Assert.False(result.IsSuccess);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG103", diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("objects[0].dimensions.radius", diagnostic.Message);
        Assert.Contains("5 units", diagnostic.Message);
    }

    [Fact]
    public void Parse_QuotedBraceInProseBeforeJson_IgnoresProseAndParsesRealObject()
    {
        string text = "He said \"use a {radius} label\" then: {\"type\":\"sphere\"}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;
        var typeNode = Assert.IsType<JsonString>(root.Get("type"));
        Assert.Equal("sphere", typeNode.Value);
    }

    [Fact]
    public void Parse_QuotedBraceInsideProseDoesNotEndBlock_ParsesCorrectly()
    {
        string text = "{\"note\":\"starts here\"} and he said \"ends with }\" but there's more: {\"other\":\"data\"}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;
        var noteNode = Assert.IsType<JsonString>(root.Get("note"));
        Assert.Equal("starts here", noteNode.Value);
    }

    [Fact]
    public void Parse_UnterminatedApostropheInProse_IgnoresAndParsesJson()
    {
        string text = "He said it's fine: {\"a\":1}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;
        var a = Assert.IsType<JsonNumber>(root.Get("a"));
        Assert.Equal(1, a.Value);
    }

    [Fact]
    public void Parse_MultipleUnterminatedApostrophesInProse_IgnoresAndParsesJson()
    {
        string text = "I don't know but here it is: {\"a\":1}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;
        var a = Assert.IsType<JsonNumber>(root.Get("a"));
        Assert.Equal(1, a.Value);
    }

    [Fact]
    public void Parse_ProseWithQuotedBraceAndApostrophe_IgnoresAndParsesJson()
    {
        string text = "He said \"use a {radius} label\" but it's fine: {\"a\":1}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;
        var a = Assert.IsType<JsonNumber>(root.Get("a"));
        Assert.Equal(1, a.Value);
    }

    [Fact]
    public void Parse_ApostrophesStraddlingJsonBlock_ParsesCorrectly()
    {
        string text = "Here's your JSON: {\"a\":1} - don't forget to check";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;
        var a = Assert.IsType<JsonNumber>(root.Get("a"));
        Assert.Equal(1, a.Value);
    }

    [Fact]
    public void Parse_LeadingApostropheMatchesInnerStringValue_ParsesCorrectly()
    {
        string text = "It's here: {\"a\":\"it's fine\"}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        JsonObject root = result.Value;
        var a = Assert.IsType<JsonString>(root.Get("a"));
        Assert.Equal("it's fine", a.Value);
    }

    [Fact]
    public void Parse_UnterminatedStringInBlock_ReturnsNLG102()
    {
        string text = "{\"a\":\"broken";

        var result = JsonParser.Parse(text);

        Assert.False(result.IsSuccess);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG102", diagnostic.Code);
    }

    [Fact]
    public void Parse_RawLlmTextWithUnclosedBlockComment_ReturnsNLG107()
    {
        string text = "Here you go: {\"radius\": 5 /* note: adjust later";

        var result = JsonParser.Parse(text);

        Assert.False(result.IsSuccess);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG107", diagnostic.Code);
        Assert.Equal(DiagnosticCategory.Syntactic, diagnostic.Category);
    }

    [Fact]
    public void Parse_UnparsableButBalancedBlock_ReturnsParseError()
    {
        string text = "Result: { \"x\": }";

        var result = JsonParser.Parse(text);

        Assert.False(result.IsSuccess);
        var diagnostic = Assert.Single(result.Diagnostics);
        // Should be NLG101 (parse error) not NLG105 (no JSON found)
        Assert.Equal("NLG101", diagnostic.Code);
    }

    [Fact]
    public void Parse_NestedCandidateAcceptedInsideFailedOuter_ReturnsOkWithOuterErrorAsWarning()
    {
        // The outer object balances ({...}) but fails to parse because of the
        // stray identifier `c` after the nested object. The inner candidate
        // {"b": 1} balances AND parses on its own, so it is accepted as the
        // result - but the outer failure must not be silently dropped.
        string text = "{\"a\": {\"b\": 1} c}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        var b = Assert.IsType<JsonNumber>(result.Value.Get("b"));
        Assert.Equal(1, b.Value);

        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Contains("'c'", warning.Message);
    }

    [Fact]
    public void Parse_QuoteContainingUnbalancedBraceBeforeRealJson_StillParsesWithoutWarnings()
    {
        // This is the load-bearing case the nested-candidate retry exists for:
        // the `{` inside the unterminated-looking quoted text never balances
        // (the in-block string tracking gets confused by the stray quote), so
        // it is skipped rather than recorded as a balanced-but-failed
        // candidate, and the real object afterward parses cleanly with no
        // warnings attached.
        string text = "He said \"take {\" then: {\"a\":1}";

        var result = JsonParser.Parse(text);

        Assert.True(result.IsSuccess);
        var a = Assert.IsType<JsonNumber>(result.Value.Get("a"));
        Assert.Equal(1, a.Value);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Parse_TokenizeFailureInCandidate_TranslatesSpanToOriginalTextCoordinates()
    {
        // The lexer rejects '#' inside the candidate block. The diagnostic's
        // span must be translated back to original-text coordinates (line 1,
        // column 10, the '#') rather than left in the extracted substring's
        // local coordinates (which would point at column 2).
        string text = "Result: {#bad}";

        var result = JsonParser.Parse(text);

        Assert.False(result.IsSuccess);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.NotNull(diagnostic.Span);
        Assert.Equal(1, diagnostic.Span!.StartLine);
        Assert.Equal(10, diagnostic.Span!.StartCol);
    }
}
