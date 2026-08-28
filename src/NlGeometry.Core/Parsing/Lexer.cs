namespace NlGeometry.Core.Parsing;

using NlGeometry.Core;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

internal enum TokenKind
{
    LeftBrace,
    RightBrace,
    LeftBracket,
    RightBracket,
    Colon,
    Comma,
    String,
    Number,
    True,
    False,
    Null,
    Identifier,
    EndOfInput
}

internal sealed record Token(TokenKind Kind, string Text, TextSpan Span);

internal static class Lexer
{
    public static Result<IReadOnlyList<Token>> Tokenize(string text)
    {
        var scanner = new Scanner(text);
        var tokens = new List<Token>();

        while (true)
        {
            Diagnostic? triviaError = SkipTrivia(scanner);
            if (triviaError is not null)
            {
                return Result<IReadOnlyList<Token>>.Fail(triviaError);
            }

            if (scanner.IsAtEnd)
            {
                tokens.Add(new Token(TokenKind.EndOfInput, string.Empty,
                    new TextSpan(scanner.Line, scanner.Col, scanner.Line, scanner.Col)));
                return Result<IReadOnlyList<Token>>.Ok(tokens);
            }

            var result = ReadToken(scanner);
            if (!result.IsSuccess)
            {
                return Result<IReadOnlyList<Token>>.Fail(result.Diagnostics);
            }
            tokens.Add(result.Value);
        }
    }

    private static bool IsHexDigit(char c)
    {
        return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
    }

    // Returns a diagnostic if trivia-skipping hit an unrecoverable condition (currently: an
    // unclosed `/* ...` block comment reaching end-of-input), otherwise null.
    private static Diagnostic? SkipTrivia(Scanner s)
    {
        while (!s.IsAtEnd)
        {
            char c = s.Current;
            if (c is ' ' or '\t' or '\r' or '\n')
            {
                s.Advance();
                continue;
            }
            if (c == '/' && s.PeekAt(1) == '/')
            {
                while (!s.IsAtEnd && s.Current != '\n') s.Advance();
                continue;
            }
            if (c == '/' && s.PeekAt(1) == '*')
            {
                int startLine = s.Line;
                int startCol = s.Col;
                s.Advance();
                s.Advance();
                while (!s.IsAtEnd && !(s.Current == '*' && s.PeekAt(1) == '/')) s.Advance();
                if (s.IsAtEnd)
                {
                    return new Diagnostic(
                        DiagnosticCodes.UnterminatedBlockComment,
                        DiagnosticSeverity.Error,
                        DiagnosticCategory.Syntactic,
                        new TextSpan(startLine, startCol, s.Line, s.Col),
                        "Unterminated block comment.");
                }
                s.Advance();
                s.Advance();
                continue;
            }
            break;
        }
        return null;
    }

    private static Result<Token> ReadToken(Scanner s)
    {
        int startLine = s.Line;
        int startCol = s.Col;
        char c = s.Current;

        switch (c)
        {
            case '{': s.Advance(); return Single(TokenKind.LeftBrace, "{", startLine, startCol, s);
            case '}': s.Advance(); return Single(TokenKind.RightBrace, "}", startLine, startCol, s);
            case '[': s.Advance(); return Single(TokenKind.LeftBracket, "[", startLine, startCol, s);
            case ']': s.Advance(); return Single(TokenKind.RightBracket, "]", startLine, startCol, s);
            case ':': s.Advance(); return Single(TokenKind.Colon, ":", startLine, startCol, s);
            case ',': s.Advance(); return Single(TokenKind.Comma, ",", startLine, startCol, s);
        }

        if (c == '"' || c == '\'')
        {
            return ReadString(s, c, startLine, startCol);
        }

        if (char.IsDigit(c) || (c == '-' && char.IsDigit(s.PeekAt(1))))
        {
            return ReadNumber(s, startLine, startCol);
        }

        if (char.IsLetter(c) || c == '_')
        {
            return ReadWord(s, startLine, startCol);
        }

        s.Advance();
        return Result<Token>.Fail(new Diagnostic(
            DiagnosticCodes.SyntaxError,
            DiagnosticSeverity.Error,
            DiagnosticCategory.Syntactic,
            new TextSpan(startLine, startCol, s.Line, s.Col),
            $"Unexpected character '{c}'"));
    }

    private static Result<Token> ReadString(Scanner s, char quote, int startLine, int startCol)
    {
        s.Advance();
        var sb = new StringBuilder();

        while (true)
        {
            if (s.IsAtEnd || s.Current == '\n')
            {
                return Result<Token>.Fail(new Diagnostic(
                    DiagnosticCodes.UnterminatedString,
                    DiagnosticSeverity.Error,
                    DiagnosticCategory.Syntactic,
                    new TextSpan(startLine, startCol, s.Line, s.Col),
                    "Unterminated string literal"));
            }

            char c = s.Current;

            if (c == quote)
            {
                s.Advance();
                return Result<Token>.Ok(new Token(TokenKind.String, sb.ToString(),
                    new TextSpan(startLine, startCol, s.Line, s.Col)));
            }

            if (c == '\\')
            {
                s.Advance();
                if (s.IsAtEnd)
                {
                    return Result<Token>.Fail(new Diagnostic(
                        DiagnosticCodes.UnterminatedString,
                        DiagnosticSeverity.Error,
                        DiagnosticCategory.Syntactic,
                        new TextSpan(startLine, startCol, s.Line, s.Col),
                        "Unterminated string literal"));
                }
                char esc = s.Current;
                switch (esc)
                {
                    case '"': sb.Append('"'); s.Advance(); break;
                    case '\'': sb.Append('\''); s.Advance(); break;
                    case '\\': sb.Append('\\'); s.Advance(); break;
                    case '/': sb.Append('/'); s.Advance(); break;
                    case 'n': sb.Append('\n'); s.Advance(); break;
                    case 't': sb.Append('\t'); s.Advance(); break;
                    case 'r': sb.Append('\r'); s.Advance(); break;
                    case 'b': sb.Append('\b'); s.Advance(); break;
                    case 'f': sb.Append('\f'); s.Advance(); break;
                    case 'u':
                        s.Advance();
                        var hex = new StringBuilder();
                        int escapeStartLine = s.Line;
                        int escapeStartCol = s.Col;
                        for (int i = 0; i < 4 && !s.IsAtEnd && s.Current != quote && s.Current != '\n'; i++)
                        {
                            if (IsHexDigit(s.Current))
                            {
                                hex.Append(s.Advance());
                            }
                            else
                            {
                                break;
                            }
                        }
                        if (hex.Length < 4)
                        {
                            if (s.IsAtEnd || s.Current == '\n')
                            {
                                return Result<Token>.Fail(new Diagnostic(
                                    DiagnosticCodes.UnterminatedString,
                                    DiagnosticSeverity.Error,
                                    DiagnosticCategory.Syntactic,
                                    new TextSpan(startLine, startCol, s.Line, s.Col),
                                    "Unterminated string literal"));
                            }
                            return Result<Token>.Fail(new Diagnostic(
                                DiagnosticCodes.SyntaxError,
                                DiagnosticSeverity.Error,
                                DiagnosticCategory.Syntactic,
                                new TextSpan(escapeStartLine, escapeStartCol, s.Line, s.Col),
                                $"Invalid \\u escape sequence '\\u{hex.ToString()}'"));
                        }
                        int code = int.Parse(hex.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        sb.Append((char)code);
                        break;
                    default:
                        sb.Append(esc);
                        s.Advance();
                        break;
                }
                continue;
            }

            sb.Append(c);
            s.Advance();
        }
    }

    private static Result<Token> ReadNumber(Scanner s, int startLine, int startCol)
    {
        var sb = new StringBuilder();
        if (s.Current == '-')
        {
            sb.Append(s.Advance());
        }
        while (!s.IsAtEnd && char.IsDigit(s.Current))
        {
            sb.Append(s.Advance());
        }
        if (!s.IsAtEnd && s.Current == '.' && char.IsDigit(s.PeekAt(1)))
        {
            sb.Append(s.Advance());
            while (!s.IsAtEnd && char.IsDigit(s.Current))
            {
                sb.Append(s.Advance());
            }
        }
        if (!s.IsAtEnd && (s.Current == 'e' || s.Current == 'E'))
        {
            int nextOffset = 1;
            if (char.IsDigit(s.PeekAt(nextOffset)))
            {
                sb.Append(s.Advance());
                while (!s.IsAtEnd && char.IsDigit(s.Current))
                {
                    sb.Append(s.Advance());
                }
            }
            else if ((s.PeekAt(nextOffset) == '+' || s.PeekAt(nextOffset) == '-') && char.IsDigit(s.PeekAt(nextOffset + 1)))
            {
                sb.Append(s.Advance());
                sb.Append(s.Advance());
                while (!s.IsAtEnd && char.IsDigit(s.Current))
                {
                    sb.Append(s.Advance());
                }
            }
        }

        return Result<Token>.Ok(new Token(TokenKind.Number, sb.ToString(),
            new TextSpan(startLine, startCol, s.Line, s.Col)));
    }

    private static Result<Token> ReadWord(Scanner s, int startLine, int startCol)
    {
        var sb = new StringBuilder();
        while (!s.IsAtEnd && (char.IsLetterOrDigit(s.Current) || s.Current == '_'))
        {
            sb.Append(s.Advance());
        }
        string word = sb.ToString();
        var span = new TextSpan(startLine, startCol, s.Line, s.Col);

        if (string.Equals(word, "true", System.StringComparison.OrdinalIgnoreCase))
        {
            return Result<Token>.Ok(new Token(TokenKind.True, word, span));
        }
        if (string.Equals(word, "false", System.StringComparison.OrdinalIgnoreCase))
        {
            return Result<Token>.Ok(new Token(TokenKind.False, word, span));
        }
        if (string.Equals(word, "null", System.StringComparison.OrdinalIgnoreCase))
        {
            return Result<Token>.Ok(new Token(TokenKind.Null, word, span));
        }
        return Result<Token>.Ok(new Token(TokenKind.Identifier, word, span));
    }

    private static Result<Token> Single(TokenKind kind, string text, int startLine, int startCol, Scanner s)
        => Result<Token>.Ok(new Token(kind, text, new TextSpan(startLine, startCol, s.Line, s.Col)));

    private sealed class Scanner
    {
        private readonly string _text;

        public Scanner(string text) => _text = text;

        public int Pos { get; private set; }
        public int Line { get; private set; } = 1;
        public int Col { get; private set; } = 1;

        public bool IsAtEnd => Pos >= _text.Length;
        public char Current => IsAtEnd ? '\0' : _text[Pos];

        public char PeekAt(int offset)
        {
            int i = Pos + offset;
            return i < _text.Length ? _text[i] : '\0';
        }

        public char Advance()
        {
            char c = _text[Pos];
            Pos++;
            if (c == '\n')
            {
                Line++;
                Col = 1;
            }
            else
            {
                Col++;
            }
            return c;
        }
    }
}
