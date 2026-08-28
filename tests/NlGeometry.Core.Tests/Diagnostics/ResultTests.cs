using Xunit;

namespace NlGeometry.Core.Tests.Diagnostics;

public class ResultTests
{
    [Fact]
    public void Ok_IsSuccessTrue_AndExposesValue()
    {
        var result = Result<int>.Ok(42);
        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Ok_WithoutWarnings_HasEmptyDiagnostics()
    {
        var result = Result<int>.Ok(1);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Ok_WithWarnings_CarriesThemWhileStillSuccessful()
    {
        var warning = new Diagnostic(
            "NLG202", DiagnosticSeverity.Warning, DiagnosticCategory.Semantic, null,
            "Field 'color' is optional and was omitted.");

        var result = Result<string>.Ok("scene", new[] { warning });

        Assert.True(result.IsSuccess);
        Assert.Equal("scene", result.Value);
        Assert.Single(result.Diagnostics);
        Assert.Equal(warning, result.Diagnostics[0]);
    }

    [Fact]
    public void Fail_WithParamsDiagnostics_IsSuccessFalse_AndCarriesThem()
    {
        var d1 = new Diagnostic("NLG101", DiagnosticSeverity.Error, DiagnosticCategory.Syntactic, null, "Unexpected token.");
        var d2 = new Diagnostic("NLG104", DiagnosticSeverity.Error, DiagnosticCategory.Syntactic, null, "Duplicate key.");

        var result = Result<int>.Fail(d1, d2);

        Assert.False(result.IsSuccess);
        Assert.Equal(2, result.Diagnostics.Count);
        Assert.Contains(d1, result.Diagnostics);
        Assert.Contains(d2, result.Diagnostics);
    }

    [Fact]
    public void Fail_WithEnumerableDiagnostics_IsSuccessFalse_AndCarriesThem()
    {
        var diags = new[]
        {
            new Diagnostic("NLG205", DiagnosticSeverity.Error, DiagnosticCategory.Semantic, null, "Unresolved reference 'x'."),
        };

        var result = Result<int>.Fail(diags.AsEnumerable());

        Assert.False(result.IsSuccess);
        Assert.Single(result.Diagnostics);
        Assert.Equal(diags[0], result.Diagnostics[0]);
    }

    [Fact]
    public void Value_OnFailedResult_ThrowsInvalidOperationException()
    {
        var result = Result<int>.Fail(new Diagnostic("NLG301", DiagnosticSeverity.Error, DiagnosticCategory.Semantic, null, "Cyclic constraints."));

        Assert.Throws<InvalidOperationException>(() => result.Value);
    }
}
