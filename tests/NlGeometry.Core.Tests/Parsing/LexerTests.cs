namespace NlGeometry.Core.Tests.Parsing;

using NlGeometry.Core;
using NlGeometry.Core.Parsing;
using Xunit;

public class LexerTests
{
    [Fact]
    public void EmptyInput_ProducesOnlyEndOfInput()
    {
        var result = Lexer.Tokenize("");

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value);
        Assert.Equal(new Token(TokenKind.EndOfInput, "", new TextSpan(1, 1, 1, 1)), result.Value[0]);
    }

    [Theory]
    [InlineData("{", 0)]
    [InlineData("}", 1)]
    [InlineData("[", 2)]
    [InlineData("]", 3)]
    [InlineData(":", 4)]
    [InlineData(",", 5)]
    public void SingleCharacter_ProducesStructuralToken(string input, int expectedKindIndex)
    {
        var expectedKinds = new[] { TokenKind.LeftBrace, TokenKind.RightBrace, TokenKind.LeftBracket, TokenKind.RightBracket, TokenKind.Colon, TokenKind.Comma };
        var expectedKind = expectedKinds[expectedKindIndex];

        var result = Lexer.Tokenize(input);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);
        Assert.Equal(new Token(expectedKind, input, new TextSpan(1, 1, 1, 2)), result.Value[0]);
        Assert.Equal(TokenKind.EndOfInput, result.Value[1].Kind);
    }

    [Fact]
    public void BraceThenBracket_TracksColumnsAcrossTokens()
    {
        var result = Lexer.Tokenize("{[");

        Assert.True(result.IsSuccess);
        Assert.Equal(new Token(TokenKind.LeftBrace, "{", new TextSpan(1, 1, 1, 2)), result.Value[0]);
        Assert.Equal(new Token(TokenKind.LeftBracket, "[", new TextSpan(1, 2, 1, 3)), result.Value[1]);
    }

    [Fact]
    public void UnrecognizedCharacter_ProducesNlg101WithSpan()
    {
        var result = Lexer.Tokenize("@");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG101", diag.Code);
        Assert.Equal(DiagnosticSeverity.Error, diag.Severity);
        Assert.Equal(DiagnosticCategory.Syntactic, diag.Category);
        Assert.Equal(new TextSpan(1, 1, 1, 2), diag.Span);
    }

    [Fact]
    public void WhitespaceBetweenTokens_IsSkipped()
    {
        var result = Lexer.Tokenize("{ \t\r\n [");

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.LeftBrace, result.Value[0].Kind);
        Assert.Equal(TokenKind.LeftBracket, result.Value[1].Kind);
    }

    [Fact]
    public void NewlineInWhitespace_AdvancesLineAndResetsColumn()
    {
        var result = Lexer.Tokenize("{\n[");

        Assert.True(result.IsSuccess);
        Assert.Equal(new TextSpan(1, 1, 1, 2), result.Value[0].Span);
        Assert.Equal(new TextSpan(2, 1, 2, 2), result.Value[1].Span);
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("42", "42")]
    [InlineData("-17", "-17")]
    [InlineData("3.14", "3.14")]
    [InlineData("-0.5", "-0.5")]
    [InlineData("2.5e10", "2.5e10")]
    [InlineData("1E-3", "1E-3")]
    public void Number_LexesRawTextWithNumberKind(string input, string expectedText)
    {
        var result = Lexer.Tokenize(input);

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.Number, result.Value[0].Kind);
        Assert.Equal(expectedText, result.Value[0].Text);
        Assert.Equal(new TextSpan(1, 1, 1, input.Length + 1), result.Value[0].Span);
    }

    [Fact]
    public void DoubleQuotedString_LexesContentWithoutQuotes()
    {
        var result = Lexer.Tokenize("\"hello\"");

        Assert.True(result.IsSuccess);
        Assert.Equal(new Token(TokenKind.String, "hello", new TextSpan(1, 1, 1, 8)), result.Value[0]);
    }

    [Theory]
    [InlineData("\"a\\\"b\"", "a\"b")]
    [InlineData("\"a\\\\b\"", "a\\b")]
    [InlineData("\"a\\nb\"", "a\nb")]
    [InlineData("\"a\\tb\"", "a\tb")]
    [InlineData("\"a\\u0041b\"", "aAb")]
    public void DoubleQuotedString_DecodesEscapeSequences(string input, string expected)
    {
        var result = Lexer.Tokenize(input);

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.String, result.Value[0].Kind);
        Assert.Equal(expected, result.Value[0].Text);
    }

    [Fact]
    public void UnterminatedString_ProducesNlg102AtEndOfInput()
    {
        var result = Lexer.Tokenize("\"abc");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG102", diag.Code);
        Assert.Equal(DiagnosticCategory.Syntactic, diag.Category);
        Assert.Equal(new TextSpan(1, 1, 1, 5), diag.Span);
    }

    [Fact]
    public void StringWithNewlineBeforeClosingQuote_ProducesNlg102()
    {
        var result = Lexer.Tokenize("\"abc\ndef\"");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG102", diag.Code);
        Assert.Equal(new TextSpan(1, 1, 1, 5), diag.Span);
    }

    [Fact]
    public void SingleQuotedString_LexesContentWithoutQuotes()
    {
        var result = Lexer.Tokenize("'hello'");

        Assert.True(result.IsSuccess);
        Assert.Equal(new Token(TokenKind.String, "hello", new TextSpan(1, 1, 1, 8)), result.Value[0]);
    }

    [Fact]
    public void SingleQuotedString_DoubleQuoteInsideNeedsNoEscape()
    {
        var result = Lexer.Tokenize("'say \"hi\"'");

        Assert.True(result.IsSuccess);
        Assert.Equal("say \"hi\"", result.Value[0].Text);
    }

    [Fact]
    public void UnquotedWord_LexesAsIdentifier()
    {
        var result = Lexer.Tokenize("radius");

        Assert.True(result.IsSuccess);
        Assert.Equal(new Token(TokenKind.Identifier, "radius", new TextSpan(1, 1, 1, 7)), result.Value[0]);
    }

    [Fact]
    public void UnquotedWordWithDigitsAndUnderscore_LexesAsIdentifier()
    {
        var result = Lexer.Tokenize("start_angle2");

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.Identifier, result.Value[0].Kind);
        Assert.Equal("start_angle2", result.Value[0].Text);
    }

    [Theory]
    [InlineData("true", 0)]
    [InlineData("TRUE", 0)]
    [InlineData("True", 0)]
    [InlineData("false", 1)]
    [InlineData("FALSE", 1)]
    [InlineData("null", 2)]
    [InlineData("NULL", 2)]
    public void KeywordWord_LexesWithCaseInsensitiveKind(string input, int expectedKindIndex)
    {
        var expectedKinds = new[] { TokenKind.True, TokenKind.False, TokenKind.Null };
        var expectedKind = expectedKinds[expectedKindIndex];

        var result = Lexer.Tokenize(input);

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedKind, result.Value[0].Kind);
        Assert.Equal(input, result.Value[0].Text);
    }

    [Fact]
    public void WordThatIsNotAKeyword_StaysIdentifier()
    {
        var result = Lexer.Tokenize("nullable");

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.Identifier, result.Value[0].Kind);
    }

    [Fact]
    public void LineComment_IsSkippedToEndOfLine()
    {
        var result = Lexer.Tokenize("{ // a comment\n}");

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.LeftBrace, result.Value[0].Kind);
        Assert.Equal(TokenKind.RightBrace, result.Value[1].Kind);
        Assert.Equal(2, result.Value[1].Span.StartLine);
    }

    [Fact]
    public void BlockComment_IsSkippedIncludingNewlines()
    {
        var result = Lexer.Tokenize("{ /* a\nmulti-line\ncomment */ }");

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.LeftBrace, result.Value[0].Kind);
        Assert.Equal(TokenKind.RightBrace, result.Value[1].Kind);
        Assert.Equal(3, result.Value[1].Span.StartLine);
    }

    [Fact]
    public void MalformedUnicodeEscape_TruncatedAtClosingQuote_ProducesNlg101()
    {
        var result = Lexer.Tokenize("\"\\u12\"");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG101", diag.Code);
        Assert.Equal(DiagnosticCategory.Syntactic, diag.Category);
        Assert.Contains("Invalid \\u escape", diag.Message);
    }

    [Fact]
    public void MalformedUnicodeEscape_NonHexChars_ProducesNlg101()
    {
        var result = Lexer.Tokenize("\"\\uXYZW\"");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG101", diag.Code);
        Assert.Contains("Invalid \\u escape", diag.Message);
    }

    [Fact]
    public void MalformedUnicodeEscape_TruncatedAtEof_ProducesNlg102()
    {
        var result = Lexer.Tokenize("\"\\u12");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG102", diag.Code);
    }

    [Fact]
    public void ExponentWithoutDigit_LexesAsNumberThenIdentifier()
    {
        var result = Lexer.Tokenize("1eabc");

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.Number, result.Value[0].Kind);
        Assert.Equal("1", result.Value[0].Text);
        Assert.Equal(TokenKind.Identifier, result.Value[1].Kind);
        Assert.Equal("eabc", result.Value[1].Text);
    }

    [Fact]
    public void DecimalWithoutFractionalPart_FailsOnUnexpectedDot()
    {
        var result = Lexer.Tokenize("5.");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG101", diag.Code);
    }

    [Fact]
    public void BareMinus_ProducesNlg101()
    {
        var result = Lexer.Tokenize("-");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG101", diag.Code);
        Assert.Equal(DiagnosticCategory.Syntactic, diag.Category);
    }

    // End of Task 4 tests

    [Fact]
    public void UnterminatedBlockComment_ProducesNlg107AtEndOfInput()
    {
        var result = Lexer.Tokenize("/*abc");

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG107", diag.Code);
        Assert.Equal(DiagnosticSeverity.Error, diag.Severity);
        Assert.Equal(DiagnosticCategory.Syntactic, diag.Category);
        Assert.Equal(new TextSpan(1, 1, 1, 6), diag.Span);
    }

    [Fact]
    public void ClosedBlockComment_StillLexesFine()
    {
        var result = Lexer.Tokenize("{ /* fine */ }");

        Assert.True(result.IsSuccess);
        Assert.Equal(TokenKind.LeftBrace, result.Value[0].Kind);
        Assert.Equal(TokenKind.RightBrace, result.Value[1].Kind);
    }
}
