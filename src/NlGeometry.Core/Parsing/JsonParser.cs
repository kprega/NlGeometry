using System.Globalization;

namespace NlGeometry.Core.Parsing;

public static class JsonParser
{
    public static Result<JsonObject> Parse(string rawLlmText)
    {
        // Scan for all candidate `{` positions
        var candidates = new List<int>();
        for (int i = 0; i < rawLlmText.Length; i++)
        {
            if (rawLlmText[i] == '{')
            {
                candidates.Add(i);
            }
        }

        // Every candidate that balances (has a matching `}`) but fails to
        // tokenize or parse is recorded here, in the order encountered. If a
        // later, nested candidate is ultimately accepted, any recorded
        // failure whose balanced region encloses the accepted one is not a
        // dead end to discard - it is the true outer diagnostic, so it is
        // surfaced as a warning on the successful result instead of being
        // silently dropped (see DESIGN.md).
        var failedCandidates = new List<FailedCandidate>();

        // Try each candidate in order
        foreach (int candidateStart in candidates)
        {
            var balanced = FindBalancedBlock(rawLlmText, candidateStart);
            if (balanced is null)
            {
                // This candidate doesn't balance, try next
                continue;
            }

            var (endIndex, startLine, startCol) = balanced.Value;
            string jsonText = rawLlmText.Substring(candidateStart, endIndex - candidateStart + 1);

            var tokenizeResult = Lexer.Tokenize(jsonText);
            if (!tokenizeResult.IsSuccess)
            {
                // Tokenization failed; translate spans back to original-text
                // coordinates exactly like the accepted-candidate path below,
                // then remember this candidate and try the next one.
                var translated = tokenizeResult.Diagnostics
                    .Select(d => d.Span is null ? d : d with { Span = TranslateSpan(d.Span, startLine, startCol) })
                    .ToArray();
                failedCandidates.Add(new FailedCandidate(candidateStart, endIndex, translated));
                continue;
            }

            var tokens = tokenizeResult.Value
                .Select(t => t with { Span = TranslateSpan(t.Span, startLine, startCol) })
                .ToList();

            var parser = new Parser(tokens);
            var root = parser.ParseRoot();

            if (parser.Error is not null)
            {
                // Parse failed; remember this candidate and try the next one.
                failedCandidates.Add(new FailedCandidate(candidateStart, endIndex, new[] { parser.Error }));
                continue;
            }

            // Success! If this candidate's balanced region sits inside an
            // earlier candidate that balanced but failed to parse, that
            // earlier failure is the true diagnostic for the surrounding
            // structure - attach it as a warning rather than dropping it.
            var warnings = new List<Diagnostic>();
            foreach (var failed in failedCandidates)
            {
                if (failed.StartIndex <= candidateStart && endIndex <= failed.EndIndex)
                {
                    warnings.AddRange(failed.Diagnostics.Select(d => d with { Severity = DiagnosticSeverity.Warning }));
                }
            }
            warnings.AddRange(parser.Warnings);

            return Result<JsonObject>.Ok(root!, warnings);
        }

        // No candidate parsed successfully. Return the first balanced-but-
        // unparseable candidate's diagnostics, if any.
        if (failedCandidates.Count > 0)
        {
            return Result<JsonObject>.Fail(failedCandidates[0].Diagnostics);
        }

        if (candidates.Count > 0)
        {
            // We found `{` but none balanced. Try tokenizing from first `{` to end
            // to get a meaningful error (e.g., unterminated string).
            int firstStart = candidates[0];
            var (startLine, startCol) = GetLineCol(rawLlmText, firstStart);
            string jsonText = rawLlmText.Substring(firstStart);

            var tokenizeResult = Lexer.Tokenize(jsonText);
            if (!tokenizeResult.IsSuccess)
            {
                var translated = tokenizeResult.Diagnostics
                    .Select(d => d.Span is null ? d : d with { Span = TranslateSpan(d.Span, startLine, startCol) })
                    .ToArray();
                return Result<JsonObject>.Fail(translated);
            }

            // Tokenized but parse will fail
            var tokens = tokenizeResult.Value
                .Select(t => t with { Span = TranslateSpan(t.Span, startLine, startCol) })
                .ToList();

            var parser = new Parser(tokens);
            var root = parser.ParseRoot();

            if (parser.Error is not null)
            {
                return Result<JsonObject>.Fail(parser.Error!);
            }

            return Result<JsonObject>.Ok(root!, parser.Warnings);
        }

        // No `{` found at all
        return Result<JsonObject>.Fail(new Diagnostic(
            DiagnosticCodes.NoJsonObjectFound, DiagnosticSeverity.Error, DiagnosticCategory.Syntactic,
            new TextSpan(1, 1, 1, 1),
            "No JSON object was found in the response text."));
    }

    // A candidate `{...}` region (character offsets in the original text)
    // that balanced but failed to tokenize or parse, along with its
    // diagnostics already translated to original-text coordinates.
    private readonly record struct FailedCandidate(int StartIndex, int EndIndex, IReadOnlyList<Diagnostic> Diagnostics);

    private static (int End, int StartLine, int StartCol)? FindBalancedBlock(string text, int openBracePos)
    {
        // Find the line/col of the opening brace
        var (startLine, startCol) = GetLineCol(text, openBracePos);

        int depth = 1;
        char? stringQuote = null;
        bool escapeNext = false;

        for (int i = openBracePos + 1; i < text.Length; i++)
        {
            char c = text[i];

            if (stringQuote is char q)
            {
                if (escapeNext)
                {
                    escapeNext = false;
                }
                else if (c == '\\')
                {
                    escapeNext = true;
                }
                else if (c == q)
                {
                    stringQuote = null;
                }
            }
            else if (c == '"' || c == '\'')
            {
                stringQuote = c;
            }
            else if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return (i, startLine, startCol);
                }
            }
        }

        return null; // Unbalanced
    }

    private static (int Line, int Col) GetLineCol(string text, int pos)
    {
        int line = 1;
        int col = 1;

        for (int i = 0; i < pos && i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                col = 1;
            }
            else
            {
                col++;
            }
        }

        return (line, col);
    }

    private static TextSpan TranslateSpan(TextSpan span, int lineOffset, int col1Offset)
    {
        int newStartLine = span.StartLine + (lineOffset - 1);
        int newStartCol = span.StartLine == 1 ? span.StartCol + (col1Offset - 1) : span.StartCol;
        int newEndLine = span.EndLine + (lineOffset - 1);
        int newEndCol = span.EndLine == 1 ? span.EndCol + (col1Offset - 1) : span.EndCol;
        return new TextSpan(newStartLine, newStartCol, newEndLine, newEndCol);
    }

    private sealed class Parser
    {
        private readonly IReadOnlyList<Token> _tokens;
        private int _pos;

        public Diagnostic? Error { get; private set; }
        public List<Diagnostic> Warnings { get; } = new();

        public Parser(IReadOnlyList<Token> tokens)
        {
            _tokens = tokens;
        }

        private Token Current => _tokens[_pos];

        private void Advance()
        {
            // Lexer.Tokenize always ends the stream with EndOfInput, so this
            // clamp is the only bounds check the parser needs.
            if (_pos < _tokens.Count - 1)
            {
                _pos++;
            }
        }

        private void Fail(string code, DiagnosticCategory category, TextSpan span, string message)
        {
            Error ??= new Diagnostic(code, DiagnosticSeverity.Error, category, span, message);
        }

        private static string ChildPath(string parentPath, string propertyName) =>
            parentPath.Length == 0 ? propertyName : $"{parentPath}.{propertyName}";

        private static string IndexPath(string parentPath, int index) => $"{parentPath}[{index}]";

        private static string PathOrRoot(string path) => path.Length == 0 ? "<root>" : path;

        private static TextSpan CombineSpan(TextSpan start, TextSpan end) =>
            new(start.StartLine, start.StartCol, end.EndLine, end.EndCol);

        public JsonObject? ParseRoot()
        {
            if (Current.Kind != TokenKind.LeftBrace)
            {
                Fail(DiagnosticCodes.SyntaxError, DiagnosticCategory.Syntactic, Current.Span,
                    $"Expected '{{' to start the JSON object, got '{Current.Text}'.");
                return null;
            }
            return ParseObject(string.Empty);
        }

        private JsonObject? ParseObject(string path)
        {
            var startSpan = Current.Span;
            Advance(); // consume {

            var properties = new List<JsonProperty>();
            var seenAt = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (Current.Kind == TokenKind.RightBrace)
            {
                var endSpan = Current.Span;
                Advance();
                return new JsonObject(properties, CombineSpan(startSpan, endSpan));
            }

            while (true)
            {
                if (Current.Kind != TokenKind.String && Current.Kind != TokenKind.Identifier)
                {
                    Fail(DiagnosticCodes.SyntaxError, DiagnosticCategory.Syntactic, Current.Span,
                        $"Expected a property name, got '{Current.Text}'.");
                    return null;
                }

                string name = Current.Text;
                var nameSpan = Current.Span;
                Advance();

                if (Current.Kind != TokenKind.Colon)
                {
                    Fail(DiagnosticCodes.SyntaxError, DiagnosticCategory.Syntactic, Current.Span,
                        $"Expected ':' after property name '{name}', got '{Current.Text}'.");
                    return null;
                }
                Advance(); // consume :

                var value = ParseValue(ChildPath(path, name));
                if (Error is not null) return null;

                if (seenAt.TryGetValue(name, out int existingIndex))
                {
                    Warnings.Add(new Diagnostic(DiagnosticCodes.DuplicateKey, DiagnosticSeverity.Warning, DiagnosticCategory.Syntactic,
                        nameSpan, $"Duplicate key '{name}' in object at {PathOrRoot(path)}; the later value replaces the earlier one."));
                    properties[existingIndex] = new JsonProperty(name, nameSpan, value!);
                }
                else
                {
                    seenAt[name] = properties.Count;
                    properties.Add(new JsonProperty(name, nameSpan, value!));
                }

                if (Current.Kind == TokenKind.Comma)
                {
                    Advance();
                    if (Current.Kind == TokenKind.RightBrace)
                    {
                        var endSpan = Current.Span;
                        Advance();
                        return new JsonObject(properties, CombineSpan(startSpan, endSpan));
                    }
                    continue;
                }

                if (Current.Kind == TokenKind.RightBrace)
                {
                    var endSpan = Current.Span;
                    Advance();
                    return new JsonObject(properties, CombineSpan(startSpan, endSpan));
                }

                Fail(DiagnosticCodes.SyntaxError, DiagnosticCategory.Syntactic, Current.Span,
                    $"Expected ',' or '}}' in object, got '{Current.Text}'.");
                return null;
            }
        }

        private JsonArray? ParseArray(string path)
        {
            var startSpan = Current.Span;
            Advance(); // consume [

            var items = new List<JsonNode>();

            if (Current.Kind == TokenKind.RightBracket)
            {
                var endSpan = Current.Span;
                Advance();
                return new JsonArray(items, CombineSpan(startSpan, endSpan));
            }

            int index = 0;
            while (true)
            {
                var item = ParseValue(IndexPath(path, index));
                if (Error is not null) return null;
                items.Add(item!);
                index++;

                if (Current.Kind == TokenKind.Comma)
                {
                    Advance();
                    if (Current.Kind == TokenKind.RightBracket)
                    {
                        var endSpan = Current.Span;
                        Advance();
                        return new JsonArray(items, CombineSpan(startSpan, endSpan));
                    }
                    continue;
                }

                if (Current.Kind == TokenKind.RightBracket)
                {
                    var endSpan = Current.Span;
                    Advance();
                    return new JsonArray(items, CombineSpan(startSpan, endSpan));
                }

                Fail(DiagnosticCodes.SyntaxError, DiagnosticCategory.Syntactic, Current.Span,
                    $"Expected ',' or ']' in array, got '{Current.Text}'.");
                return null;
            }
        }

        private JsonNode? ParseValue(string path)
        {
            switch (Current.Kind)
            {
                case TokenKind.LeftBrace:
                    return ParseObject(path);
                case TokenKind.LeftBracket:
                    return ParseArray(path);
                case TokenKind.String:
                    {
                        var token = Current;
                        Advance();
                        return new JsonString(token.Text, token.Span);
                    }
                case TokenKind.Number:
                    {
                        var numberToken = Current;
                        Advance();
                        if (Current.Kind == TokenKind.Identifier)
                        {
                            var unitToken = Current;
                            var combinedSpan = new TextSpan(numberToken.Span.StartLine, numberToken.Span.StartCol,
                                unitToken.Span.EndLine, unitToken.Span.EndCol);
                            Fail(DiagnosticCodes.NumberWithUnitWord, DiagnosticCategory.Syntactic, combinedSpan,
                                $"field {PathOrRoot(path)}: expected number, got \"{numberToken.Text} {unitToken.Text}\".");
                            return null;
                        }
                        return new JsonNumber(double.Parse(numberToken.Text, CultureInfo.InvariantCulture), numberToken.Span);
                    }
                case TokenKind.True:
                    {
                        var token = Current;
                        Advance();
                        return new JsonBool(true, token.Span);
                    }
                case TokenKind.False:
                    {
                        var token = Current;
                        Advance();
                        return new JsonBool(false, token.Span);
                    }
                case TokenKind.Null:
                    {
                        var token = Current;
                        Advance();
                        return new JsonNull(token.Span);
                    }
                default:
                    Fail(DiagnosticCodes.SyntaxError, DiagnosticCategory.Syntactic, Current.Span,
                        $"Expected a value at {PathOrRoot(path)}, got '{Current.Text}'.");
                    return null;
            }
        }
    }
}
