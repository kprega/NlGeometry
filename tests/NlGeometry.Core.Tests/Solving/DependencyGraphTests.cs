using NlGeometry.Core.Ir;
using NlGeometry.Core.Solving;
using Xunit;

namespace NlGeometry.Core.Tests.Solving;

public class DependencyGraphTests
{
    private static TextSpan S(int line = 1) => new TextSpan(line, 1, line, 1);

    private static ObjectDef Obj(string id) =>
        new ObjectDef(id, PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 1, ["y"] = 1, ["z"] = 1 }, null, S());

    private static LayoutDef Layout(string id, string memberId, int count) =>
        new LayoutDef(id, LayoutKind.Linear, memberId, count,
            new LayoutParams(null, null, null, null, null, null, null, false, null, null), S());

    [Fact]
    public void StandaloneObjectsWithNoConstraints_ReturnDeclarationOrder()
    {
        var scene = new SceneIr(
            new[] { Obj("a"), Obj("b"), Obj("c") },
            System.Array.Empty<LayoutDef>(),
            System.Array.Empty<ConstraintDef>(),
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "a", "b", "c" }, result.Value);
    }

    [Fact]
    public void LayoutMember_IsExcludedFromUnits_LayoutIdIsUsedInstead()
    {
        var scene = new SceneIr(
            new[] { Obj("leg"), Obj("top") },
            new[] { Layout("legs", "leg", 4) },
            System.Array.Empty<ConstraintDef>(),
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "top", "legs" }, result.Value);
    }

    private static ConstraintDef Constraint(ConstraintKind kind, string subject, string reference) =>
        new ConstraintDef(kind, subject, reference, null, 0, null, S());

    [Fact]
    public void ConstraintReferencingConsumedMember_AsReference_FailsWithNLG304()
    {
        var scene = new SceneIr(
            new[] { Obj("leg"), Obj("table") },
            new[] { Layout("legs", "leg", 4) },
            new[] { Constraint(ConstraintKind.Beside, "table", "leg") },
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG304", diag.Code);
        Assert.Equal(DiagnosticSeverity.Error, diag.Severity);
        Assert.Equal(DiagnosticCategory.Semantic, diag.Category);
        Assert.Contains("leg", diag.Message);
        Assert.Contains("legs", diag.Message);
    }

    [Fact]
    public void ConstraintReferencingConsumedMember_AsSubject_FailsWithNLG304()
    {
        var scene = new SceneIr(
            new[] { Obj("leg"), Obj("table") },
            new[] { Layout("legs", "leg", 4) },
            new[] { Constraint(ConstraintKind.Beside, "leg", "table") },
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG304", diag.Code);
    }

    [Fact]
    public void ConstraintDependency_ReordersSubjectAfterReference()
    {
        // "a" depends on "c" (references it), so c must resolve before a even though a is declared first.
        var scene = new SceneIr(
            new[] { Obj("a"), Obj("b"), Obj("c") },
            System.Array.Empty<LayoutDef>(),
            new[] { Constraint(ConstraintKind.Beside, "a", "c") },
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "c", "a", "b" }, result.Value);
    }

    [Fact]
    public void LayoutUnit_CanDependOnStandaloneObject()
    {
        var scene = new SceneIr(
            new[] { Obj("leg"), Obj("top") },
            new[] { Layout("legs", "leg", 4) },
            new[] { Constraint(ConstraintKind.AtCenterOf, "legs", "top") },
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "top", "legs" }, result.Value);
    }

    [Fact]
    public void DirectCycle_FailsWithNLG301ListingCycleInOrder()
    {
        var scene = new SceneIr(
            new[] { Obj("a"), Obj("b"), Obj("c") },
            System.Array.Empty<LayoutDef>(),
            new[]
            {
                Constraint(ConstraintKind.Beside, "a", "b"),
                Constraint(ConstraintKind.Beside, "b", "c"),
                Constraint(ConstraintKind.Beside, "c", "a"),
            },
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG301", diag.Code);
        Assert.Contains("a -> b -> c -> a", diag.Message);
    }

    [Fact]
    public void SelfReferencingConstraint_FailsWithNLG301()
    {
        var scene = new SceneIr(
            new[] { Obj("a") },
            System.Array.Empty<LayoutDef>(),
            new[] { Constraint(ConstraintKind.AlignedWith, "a", "a") },
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG301", diag.Code);
        Assert.Contains("a -> a", diag.Message);
    }

    [Fact]
    public void TwoLayoutsSharingSameMemberId_FailsWithClearDiagnosticNamingMemberAndBothLayouts()
    {
        var scene = new SceneIr(
            new[] { Obj("leg"), Obj("top") },
            new[] { Layout("legs_a", "leg", 4), Layout("legs_b", "leg", 4) },
            System.Array.Empty<ConstraintDef>(),
            null);

        var result = DependencyGraph.TopologicalOrder(scene);

        Assert.False(result.IsSuccess);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, diag.Severity);
        Assert.Equal(DiagnosticCategory.Semantic, diag.Category);
        Assert.Contains("leg", diag.Message);
        Assert.Contains("legs_a", diag.Message);
        Assert.Contains("legs_b", diag.Message);
    }
}
