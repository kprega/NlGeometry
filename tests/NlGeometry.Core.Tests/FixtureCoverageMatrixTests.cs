using NlGeometry.Core.Ir;
using NlGeometry.Core.Parsing;
using NlGeometry.Core.Semantics;
using NlGeometry.Core.Solving;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace NlGeometry.Core.Tests;

public class FixtureCoverageMatrixTests
{
    private sealed record FixtureFile(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("keywords")] List<string> Keywords,
        [property: JsonPropertyName("example_prompt")] string ExamplePrompt,
        [property: JsonPropertyName("repair_fixture")] string? RepairFixture,
        [property: JsonPropertyName("response")] string Response);

    private static readonly string FixturesDir =
        Path.Combine(AppContext.BaseDirectory, "fixtures");

    private static readonly string[] BriefPrompts =
    {
        "Create a sphere of radius 5 at the origin.",
        "Make a 3x3 grid of red cubes with 2 units of spacing.",
        "Place a cone on top of a cylinder.",
        "Arrange 6 spheres in a circle of radius 10, centered on a large flat box.",
        "Build a simple table: a wide flat box on top of four vertical cylinders arranged as a grid.",
        "Stack five cubes of decreasing size on top of a wide base."
    };

    private static List<FixtureFile> LoadAll()
    {
        Assert.True(Directory.Exists(FixturesDir),
            $"Fixtures directory not found at {FixturesDir}.");
        var files = Directory.GetFiles(FixturesDir, "*.json");
        var result = new List<FixtureFile>();
        foreach (var file in files)
        {
            var fixture = JsonSerializer.Deserialize<FixtureFile>(File.ReadAllText(file));
            Assert.NotNull(fixture);
            result.Add(fixture!);
        }
        return result;
    }

    private static SceneIr? TryResolve(string rawResponse)
    {
        var parseResult = JsonParser.Parse(rawResponse);
        if (!parseResult.IsSuccess) return null;
        var analyzeResult = SemanticAnalyzer.Analyze(parseResult.Value);
        return analyzeResult.IsSuccess ? analyzeResult.Value : null;
    }

    [Fact]
    public void At_least_25_fixtures_are_shipped()
    {
        Assert.True(LoadAll().Count >= 25,
            $"Expected at least 25 fixtures, found {LoadAll().Count}.");
    }

    [Fact]
    public void Every_primitive_kind_is_covered_by_a_well_formed_fixture()
    {
        var covered = new HashSet<PrimitiveKind>();
        foreach (var f in LoadAll())
        {
            var scene = TryResolve(f.Response);
            if (scene is null) continue;
            foreach (var obj in scene.Objects) covered.Add(obj.Kind);
        }
        foreach (PrimitiveKind kind in Enum.GetValues<PrimitiveKind>())
            Assert.True(covered.Contains(kind), $"No fixture produces a {kind} object.");
    }

    [Fact]
    public void Every_layout_kind_is_covered_by_a_well_formed_fixture()
    {
        var covered = new HashSet<LayoutKind>();
        foreach (var f in LoadAll())
        {
            var scene = TryResolve(f.Response);
            if (scene is null) continue;
            foreach (var layout in scene.Layouts) covered.Add(layout.Kind);
        }
        foreach (LayoutKind kind in Enum.GetValues<LayoutKind>())
            Assert.True(covered.Contains(kind), $"No fixture produces a {kind} layout.");
    }

    [Fact]
    public void Every_constraint_kind_is_covered_by_a_well_formed_fixture()
    {
        var covered = new HashSet<ConstraintKind>();
        foreach (var f in LoadAll())
        {
            var scene = TryResolve(f.Response);
            if (scene is null) continue;
            foreach (var c in scene.Constraints) covered.Add(c.Kind);
        }
        foreach (ConstraintKind kind in Enum.GetValues<ConstraintKind>())
            Assert.True(covered.Contains(kind), $"No fixture produces a {kind} constraint.");
    }

    [Fact]
    public void At_least_three_fixtures_combine_a_layout_with_a_constraint()
    {
        var comboCount = LoadAll().Count(f =>
        {
            var scene = TryResolve(f.Response);
            return scene is { Layouts.Count: > 0, Constraints.Count: > 0 };
        });
        Assert.True(comboCount >= 3,
            $"Expected at least 3 layout+constraint combo fixtures, found {comboCount}.");
    }

    [Fact]
    public void At_least_four_malformed_fixtures_cover_four_distinct_failure_families()
    {
        // NOTE on two corrections to the originally-specified version of this fact:
        //
        // 1. The unsupported-operation family is identified by NLG207 (the top-level
        //    "unsupported_request" short-circuit in SemanticAnalyzer.Analyze), not NLG201.
        //    NLG201 is raised for an unsupported primitive/layout kind nested inside an
        //    otherwise-parseable request; the shipped unsupported_operation_chair fixture uses
        //    the top-level "unsupported_request" field instead, which short-circuits to NLG207
        //    before any object/layout kind is ever inspected.
        //
        // 2. NLG303 (contradictory constraints) is never raised by SemanticAnalyzer.Analyze --
        //    it is raised only by ConstraintSolver.Solve (see Solving/ConstraintSolver.cs),
        //    which runs after semantic analysis succeeds. A fixture in this family parses and
        //    analyzes cleanly (it is structurally and referentially valid IR) and only fails
        //    once the solver detects the contradiction. So when Analyze succeeds, this fact
        //    also runs the real ConstraintSolver.Solve stage and inspects its diagnostics --
        //    otherwise the contradictory_constraints family could never be detected by any
        //    fixture, since that diagnostic code does not exist in SemanticAnalyzer.
        var families = new HashSet<string>();
        foreach (var f in LoadAll())
        {
            var parseResult = JsonParser.Parse(f.Response);
            if (!parseResult.IsSuccess)
            {
                families.Add("structurally_invalid");
                continue;
            }
            var analyzeResult = SemanticAnalyzer.Analyze(parseResult.Value);
            if (!analyzeResult.IsSuccess)
            {
                foreach (var diag in analyzeResult.Diagnostics)
                {
                    if (diag.Code == "NLG205") families.Add("unresolvable_reference");
                    if (diag.Code == "NLG207") families.Add("unsupported_operation");
                }
                continue;
            }

            var solveResult = ConstraintSolver.Solve(analyzeResult.Value);
            if (!solveResult.IsSuccess)
            {
                foreach (var diag in solveResult.Diagnostics)
                {
                    if (diag.Code == "NLG303") families.Add("contradictory_constraints");
                }
            }
        }
        Assert.True(families.Count >= 4,
            $"Expected 4 distinct malformed-fixture failure families, found: {string.Join(", ", families)}.");
    }

    [Fact]
    public void All_six_brief_example_prompts_are_present_verbatim()
    {
        var examplePrompts = LoadAll().Select(f => f.ExamplePrompt).ToHashSet();
        foreach (var prompt in BriefPrompts)
            Assert.True(examplePrompts.Contains(prompt),
                $"Brief prompt not found verbatim among fixtures: \"{prompt}\"");
    }
}
