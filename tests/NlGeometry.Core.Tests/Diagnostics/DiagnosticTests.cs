using Xunit;

namespace NlGeometry.Core.Tests.Diagnostics;

public class DiagnosticTests
{
    [Fact]
    public void TextSpan_ExposesLineAndColumnBounds()
    {
        var span = new TextSpan(StartLine: 2, StartCol: 5, EndLine: 2, EndCol: 12);
        Assert.Equal(2, span.StartLine);
        Assert.Equal(5, span.StartCol);
        Assert.Equal(2, span.EndLine);
        Assert.Equal(12, span.EndCol);
    }

    [Fact]
    public void TextSpan_EqualityIsByValue()
    {
        var a = new TextSpan(1, 1, 1, 4);
        var b = new TextSpan(1, 1, 1, 4);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Diagnostic_ExposesAllConstructorFields()
    {
        var span = new TextSpan(3, 1, 3, 9);
        var diagnostic = new Diagnostic(
            Code: "NLG101",
            Severity: DiagnosticSeverity.Error,
            Category: DiagnosticCategory.Syntactic,
            Span: span,
            Message: "Unexpected token '}'.");

        Assert.Equal("NLG101", diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(DiagnosticCategory.Syntactic, diagnostic.Category);
        Assert.Equal(span, diagnostic.Span);
        Assert.Equal("Unexpected token '}'.", diagnostic.Message);
    }

    [Fact]
    public void Diagnostic_AllowsNullSpan()
    {
        var diagnostic = new Diagnostic(
            Code: "NLG206",
            Severity: DiagnosticSeverity.Error,
            Category: DiagnosticCategory.Semantic,
            Span: null,
            Message: "Object count exceeds the cap of 500.");

        Assert.Null(diagnostic.Span);
    }

    [Fact]
    public void Diagnostic_EqualityIsByValue()
    {
        var span = new TextSpan(1, 1, 1, 2);
        var a = new Diagnostic("NLG104", DiagnosticSeverity.Error, DiagnosticCategory.Syntactic, span, "Duplicate key 'id'.");
        var b = new Diagnostic("NLG104", DiagnosticSeverity.Error, DiagnosticCategory.Syntactic, span, "Duplicate key 'id'.");
        Assert.Equal(a, b);
    }

    [Fact]
    public void DiagnosticSeverity_HasErrorAndWarningMembers()
    {
        Assert.True(System.Enum.IsDefined(typeof(DiagnosticSeverity), DiagnosticSeverity.Error));
        Assert.True(System.Enum.IsDefined(typeof(DiagnosticSeverity), DiagnosticSeverity.Warning));
    }

    [Fact]
    public void DiagnosticCategory_HasSyntacticAndSemanticMembers()
    {
        Assert.True(System.Enum.IsDefined(typeof(DiagnosticCategory), DiagnosticCategory.Syntactic));
        Assert.True(System.Enum.IsDefined(typeof(DiagnosticCategory), DiagnosticCategory.Semantic));
    }
}
