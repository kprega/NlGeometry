using NlGeometry.Core.Ir;
using NlGeometry.Core.Parsing;
using NlGeometry.Core.Semantics;
using Xunit;

namespace NlGeometry.Core.Tests.Semantics;

public class SemanticAnalyzerTests
{
    private static JsonObject ParseRoot(string json)
    {
        var parsed = JsonParser.Parse(json);
        Assert.True(parsed.IsSuccess);
        return parsed.Value;
    }

    [Fact]
    public void Analyze_ValidScene_MapsCaseInsensitiveFieldsSnakeCaseTypesAndColors()
    {
        const string json = """
        {
          "Objects": [
            { "ID": "base", "Type": "box", "Dimensions": { "X": 10, "Y": 10, "Z": 1 }, "Color": "gray" },
            { "id": "ball", "type": "sphere", "dimensions": { "radius": 2 }, "color": "#FF0000" }
          ],
          "Layouts": [
            { "id": "ring", "kind": "radial", "member": "ball", "count": 4, "params": { "radius": 8 } }
          ],
          "Constraints": [
            { "type": "on_top_of", "subject": "ring", "reference": "base" }
          ]
        }
        """;

        var result = SemanticAnalyzer.Analyze(ParseRoot(json));

        Assert.True(result.IsSuccess);
        var scene = result.Value;
        Assert.Equal(2, scene.Objects.Count);

        var baseObj = scene.Objects.Single(o => o.Id == "base");
        Assert.Equal(PrimitiveKind.Box, baseObj.Kind);
        Assert.Equal(10, baseObj.Dimensions["x"]);
        Assert.Equal(10, baseObj.Dimensions["y"]);
        Assert.Equal(1, baseObj.Dimensions["z"]);
        Assert.Equal(new ColorSpec(128, 128, 128, "gray"), baseObj.Color);

        var ball = scene.Objects.Single(o => o.Id == "ball");
        Assert.Equal(PrimitiveKind.Sphere, ball.Kind);
        Assert.Equal(2, ball.Dimensions["radius"]);
        Assert.Equal(new ColorSpec(255, 0, 0, null), ball.Color);

        var layout = Assert.Single(scene.Layouts);
        Assert.Equal("ring", layout.Id);
        Assert.Equal(LayoutKind.Radial, layout.Kind);
        Assert.Equal("ball", layout.MemberId);
        Assert.Equal(4, layout.Count);
        Assert.Equal(8, layout.Params.Radius);

        var constraint = Assert.Single(scene.Constraints);
        Assert.Equal(ConstraintKind.OnTopOf, constraint.Kind);
        Assert.Equal("ring", constraint.SubjectId);
        Assert.Equal("base", constraint.ReferenceId);
        Assert.Null(scene.UnsupportedReason);
    }

    [Fact]
    public void Analyze_UnknownObjectType_ReportsNLG201WithSupportedKinds()
    {
        const string json = """{ "objects": [ { "id": "a", "type": "pyramid", "dimensions": {} } ] }""";
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG201", diag.Code);
        Assert.Contains("box", diag.Message);
        Assert.Contains("sphere", diag.Message);
    }

    [Fact]
    public void Analyze_UnknownLayoutKind_ReportsNLG201WithSupportedKinds()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "spiral", "member": "a", "count": 3 } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG201", diag.Code);
        Assert.Contains("grid", diag.Message);
    }

    [Fact]
    public void Analyze_UnknownConstraintType_ReportsNLG201WithSupportedKinds()
    {
        const string json = """
        {
          "objects": [
            { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } },
            { "id": "b", "type": "sphere", "dimensions": { "radius": 1 } }
          ],
          "constraints": [ { "type": "orbits", "subject": "a", "reference": "b" } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG201", diag.Code);
        Assert.Contains("on_top_of", diag.Message);
    }

    [Theory]
    [InlineData("sphere", "radius")]
    [InlineData("box", "x, y, z")]
    [InlineData("cylinder", "radius, height")]
    [InlineData("cone", "radius, height")]
    [InlineData("plane", "x, y")]
    public void Analyze_ObjectMissingDimensionFields_ReportsNLG202(string type, string expectedMissingList)
    {
        var json = $$"""{ "objects": [ { "id": "a", "type": "{{type}}", "dimensions": {} } ] }""";
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG202", diag.Code);
        Assert.Contains(expectedMissingList, diag.Message);
    }

    [Fact]
    public void Analyze_NonPositiveDimension_ReportsNLG203()
    {
        const string json = """{ "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": -2 } } ] }""";
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG203", diag.Code);
        Assert.Contains("radius", diag.Message);
    }

    [Fact]
    public void Analyze_LayoutCountBelowOne_ReportsNLG203()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "linear", "member": "a", "count": 0 } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG203", diag.Code);
        Assert.Contains("count", diag.Message);
    }

    [Fact]
    public void Analyze_GridRowsColsMismatch_ReportsNLG203()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "grid", "member": "a", "count": 9,
            "params": { "rows": 2, "cols": 3 } } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG203", diag.Code);
        Assert.Contains("2x3", diag.Message);
    }

    [Fact]
    public void Analyze_DuplicateObjectId_ReportsNLG204()
    {
        const string json = """
        {
          "objects": [
            { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } },
            { "id": "a", "type": "box", "dimensions": { "x": 1, "y": 1, "z": 1 } }
          ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG204", diag.Code);
        Assert.Contains("a", diag.Message);
    }

    [Fact]
    public void Analyze_DuplicateAcrossObjectAndLayoutId_ReportsNLG204()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "a", "kind": "linear", "member": "a", "count": 2 } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG204", diag.Code);
    }

    [Fact]
    public void Analyze_UnknownConstraintReference_ReportsNLG205WithKnownIds()
    {
        const string json = """
        {
          "objects": [
            { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } },
            { "id": "b", "type": "sphere", "dimensions": { "radius": 1 } }
          ],
          "constraints": [ { "type": "beside", "subject": "a", "reference": "ghost" } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG205", diag.Code);
        Assert.Contains("ghost", diag.Message);
        Assert.Contains("a", diag.Message);
        Assert.Contains("b", diag.Message);
    }

    [Fact]
    public void Analyze_ExpandedCountAbove500_ReportsNLG206AndDoesNotCap()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "linear", "member": "a", "count": 501 } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG206", diag.Code);
        Assert.Contains("500", diag.Message);
        Assert.Contains("502", diag.Message);
    }

    [Fact]
    public void Analyze_UnsupportedRequest_ReportsNLG207WithLlmReason()
    {
        const string json = """{ "unsupported_request": "A chair requires freeform surfaces this tool does not model." }""";
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG207", diag.Code);
        Assert.Contains("freeform surfaces", diag.Message);
    }

    [Fact]
    public void Analyze_GridMissingColsOnly_ReportsNLG202NamingOnlyCols()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "grid", "member": "a", "count": 6,
            "params": { "rows": 2 } } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG202", diag.Code);
        Assert.Contains("cols", diag.Message);
        Assert.DoesNotContain("rows,", diag.Message);
    }

    [Fact]
    public void Analyze_GridFractionalRows_ReportsNLG202NamingRows()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "grid", "member": "a", "count": 6,
            "params": { "rows": 2.9, "cols": 3 } } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG202", diag.Code);
        Assert.Contains("rows", diag.Message);
        Assert.Contains("whole number", diag.Message);
    }

    [Fact]
    public void Analyze_FractionalCount_ReportsNLG202Unchanged()
    {
        const string json = """
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "linear", "member": "a", "count": 2.9 } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG202", diag.Code);
        Assert.Contains("count", diag.Message);
        Assert.Contains("whole number", diag.Message);
    }

    [Fact]
    public void Analyze_RadialStartAngleDeg_MapsToLayoutParamsStartAngleDeg()
    {
        const string json = """
        {
          "objects": [ { "id": "b", "type": "box", "dimensions": { "x": 1, "y": 0.2, "z": 2 } } ],
          "layouts": [ { "id": "signs", "kind": "radial", "member": "b", "count": 4,
            "params": { "radius": 5, "start_angle_deg": 45, "orient_radial": true } } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.True(result.IsSuccess);
        var layout = Assert.Single(result.Value.Layouts);
        Assert.Equal(45, layout.Params.StartAngleDeg);
        Assert.True(layout.Params.OrientRadial);
    }

    [Theory]
    [InlineData(-2, -2, 4)]
    [InlineData(-3, -3, 9)]
    [InlineData(-1, -5, 5)]
    public void Analyze_NegativeRowsAndColsThatStillMatchCount_ReportsNLG203(int rows, int cols, int count)
    {
        // rows*cols == count even though both are negative -- this is exactly the input
        // that previously slipped past the rows*cols==count check, then crashed downstream
        // in LayoutExpander/ConstraintSolver with zero real placements.
        var json = $$"""
        {
          "objects": [ { "id": "a", "type": "sphere", "dimensions": { "radius": 1 } } ],
          "layouts": [ { "id": "l", "kind": "grid", "member": "a", "count": {{count}},
            "params": { "rows": {{rows}}, "cols": {{cols}} } } ]
        }
        """;
        var result = SemanticAnalyzer.Analyze(ParseRoot(json));
        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG203", diag.Code);
    }
}
