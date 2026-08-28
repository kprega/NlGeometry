using NlGeometry.Core.Ir;
using NlGeometry.Core.MathTypes;
using NlGeometry.Core.Solving;
using Xunit;

namespace NlGeometry.Core.Tests.Solving;

public class ConstraintSolverTests
{
    private static TextSpan Span(int line = 1) => new TextSpan(line, 1, line, 1);

    [Fact]
    public void LocalBox_MatchesConventionPerPrimitiveKind()
    {
        var sphere = ConstraintSolver.LocalBox(new ObjectDef("s", PrimitiveKind.Sphere, new Dictionary<string, double> { ["radius"] = 2 }, null, Span()));
        Assert.Equal(new Vec3(-2, -2, 0), sphere.Min);
        Assert.Equal(new Vec3(2, 2, 4), sphere.Max);

        var box = ConstraintSolver.LocalBox(new ObjectDef("b", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 4, ["y"] = 6, ["z"] = 3 }, null, Span()));
        Assert.Equal(new Vec3(-2, -3, 0), box.Min);
        Assert.Equal(new Vec3(2, 3, 3), box.Max);

        var cyl = ConstraintSolver.LocalBox(new ObjectDef("c", PrimitiveKind.Cylinder, new Dictionary<string, double> { ["radius"] = 3, ["height"] = 5 }, null, Span()));
        Assert.Equal(new Vec3(-3, -3, 0), cyl.Min);
        Assert.Equal(new Vec3(3, 3, 5), cyl.Max);

        var cone = ConstraintSolver.LocalBox(new ObjectDef("k", PrimitiveKind.Cone, new Dictionary<string, double> { ["radius"] = 2, ["height"] = 3 }, null, Span()));
        Assert.Equal(new Vec3(-2, -2, 0), cone.Min);
        Assert.Equal(new Vec3(2, 2, 3), cone.Max);

        var plane = ConstraintSolver.LocalBox(new ObjectDef("p", PrimitiveKind.Plane, new Dictionary<string, double> { ["x"] = 8, ["y"] = 10 }, null, Span()));
        Assert.Equal(new Vec3(-4, -5, 0), plane.Min);
        Assert.Equal(new Vec3(4, 5, 0), plane.Max);
    }

    [Fact]
    public void Solve_SingleObjectAtOrigin_PlacesAtWorldOriginWithIdentityNaming()
    {
        var scene = new SceneIr(
            new[] { new ObjectDef("s1", PrimitiveKind.Sphere, new Dictionary<string, double> { ["radius"] = 1 }, null, Span()) },
            Array.Empty<LayoutDef>(),
            Array.Empty<ConstraintDef>(),
            null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        var primitive = Assert.Single(result.Value.Primitives);
        Assert.Equal("s1", primitive.Name);
        Assert.Equal("", primitive.GroupId);
        Assert.Equal("s1", primitive.Role);
        Assert.Equal(Vec3.Zero, primitive.Frame.Origin);
        Assert.Empty(result.Value.Groups);
    }

    [Fact]
    public void Solve_MultipleRoots_PlacedLeftToRightAlongXWithGapOne()
    {
        var a = new ObjectDef("a", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 2, ["y"] = 2, ["z"] = 2 }, null, Span(1));
        var b = new ObjectDef("b", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 4, ["y"] = 2, ["z"] = 2 }, null, Span(2));
        var scene = new SceneIr(new[] { a, b }, Array.Empty<LayoutDef>(), Array.Empty<ConstraintDef>(), null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Vec3(0, 0, 0), result.Value.Primitives[0].Frame.Origin);
        Assert.Equal(new Vec3(4, 0, 0), result.Value.Primitives[1].Frame.Origin);
    }

    [Fact]
    public void Solve_OnTopOf_StacksAndCentersExactly()
    {
        var cylinder = new ObjectDef("cyl", PrimitiveKind.Cylinder, new Dictionary<string, double> { ["radius"] = 3, ["height"] = 5 }, null, Span(1));
        var cone = new ObjectDef("cone", PrimitiveKind.Cone, new Dictionary<string, double> { ["radius"] = 2, ["height"] = 3 }, null, Span(2));
        var constraint = new ConstraintDef(ConstraintKind.OnTopOf, "cone", "cyl", null, 0, null, Span(3));
        var scene = new SceneIr(new[] { cylinder, cone }, Array.Empty<LayoutDef>(), new[] { constraint }, null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Vec3(0, 0, 5), result.Value.Primitives[1].Frame.Origin);
    }

    [Fact]
    public void Solve_Beside_DefaultDirectionAndExplicitDirectionWithGap()
    {
        var boxDims = new Dictionary<string, double> { ["x"] = 2, ["y"] = 2, ["z"] = 2 };

        var sceneDefault = new SceneIr(
            new[]
            {
                new ObjectDef("a", PrimitiveKind.Box, boxDims, null, Span(1)),
                new ObjectDef("s", PrimitiveKind.Box, boxDims, null, Span(2))
            },
            Array.Empty<LayoutDef>(),
            new[] { new ConstraintDef(ConstraintKind.Beside, "s", "a", null, 1, null, Span(3)) },
            null);
        var resultDefault = ConstraintSolver.Solve(sceneDefault);
        Assert.True(resultDefault.IsSuccess);
        Assert.Equal(new Vec3(3, 0, 0), resultDefault.Value.Primitives[1].Frame.Origin);

        var sceneNegY = new SceneIr(
            new[]
            {
                new ObjectDef("a", PrimitiveKind.Box, boxDims, null, Span(1)),
                new ObjectDef("t", PrimitiveKind.Box, boxDims, null, Span(2))
            },
            Array.Empty<LayoutDef>(),
            new[] { new ConstraintDef(ConstraintKind.Beside, "t", "a", Direction.NegY, 2, null, Span(3)) },
            null);
        var resultNegY = ConstraintSolver.Solve(sceneNegY);
        Assert.True(resultNegY.IsSuccess);
        Assert.Equal(new Vec3(0, -4, 0), resultNegY.Value.Primitives[1].Frame.Origin);
    }

    [Fact]
    public void Solve_Inside_CentersWhenItFits_AndReturnsNLG302WhenItDoesNot()
    {
        var container = new ObjectDef("box1", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 10, ["y"] = 10, ["z"] = 10 }, null, Span(1));
        var sphere = new ObjectDef("ball", PrimitiveKind.Sphere, new Dictionary<string, double> { ["radius"] = 2 }, null, Span(2));
        var fitScene = new SceneIr(new[] { container, sphere }, Array.Empty<LayoutDef>(),
            new[] { new ConstraintDef(ConstraintKind.Inside, "ball", "box1", null, 0, null, Span(3)) }, null);

        var fitResult = ConstraintSolver.Solve(fitScene);
        Assert.True(fitResult.IsSuccess);
        Assert.Equal(new Vec3(0, 0, 3), fitResult.Value.Primitives[1].Frame.Origin);

        var oversized = new ObjectDef("crate", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 20, ["y"] = 5, ["z"] = 5 }, null, Span(2));
        var overflowScene = new SceneIr(new[] { container, oversized }, Array.Empty<LayoutDef>(),
            new[] { new ConstraintDef(ConstraintKind.Inside, "crate", "box1", null, 0, null, Span(3)) }, null);

        var overflowResult = ConstraintSolver.Solve(overflowScene);
        Assert.False(overflowResult.IsSuccess);
        var diagnostic = Assert.Single(overflowResult.Diagnostics);
        Assert.Equal("NLG302", diagnostic.Code);
        Assert.Contains("20", diagnostic.Message);
        Assert.Contains("10", diagnostic.Message);
    }

    [Fact]
    public void Solve_AtCenterOf_And_AlignedWith_ComputeExactCoords()
    {
        var hull = new ObjectDef("hull", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 6, ["y"] = 4, ["z"] = 8 }, null, Span(1));
        var core = new ObjectDef("core", PrimitiveKind.Sphere, new Dictionary<string, double> { ["radius"] = 1 }, null, Span(2));
        var centerScene = new SceneIr(new[] { hull, core }, Array.Empty<LayoutDef>(),
            new[] { new ConstraintDef(ConstraintKind.AtCenterOf, "core", "hull", null, 0, null, Span(3)) }, null);

        var centerResult = ConstraintSolver.Solve(centerScene);
        Assert.True(centerResult.IsSuccess);
        Assert.Equal(new Vec3(0, 0, 3), centerResult.Value.Primitives[1].Frame.Origin);

        var a = new ObjectDef("a", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 2, ["y"] = 2, ["z"] = 2 }, null, Span(1));
        var b = new ObjectDef("b", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 4, ["y"] = 2, ["z"] = 2 }, null, Span(2));
        var m = new ObjectDef("m", PrimitiveKind.Sphere, new Dictionary<string, double> { ["radius"] = 1 }, null, Span(3));
        var alignScene = new SceneIr(new[] { a, b, m }, Array.Empty<LayoutDef>(),
            new[] { new ConstraintDef(ConstraintKind.AlignedWith, "m", "b", null, 0, Axis.X, Span(4)) }, null);

        var alignResult = ConstraintSolver.Solve(alignScene);
        Assert.True(alignResult.IsSuccess);
        Assert.Equal(new Vec3(4, 0, 0), alignResult.Value.Primitives[2].Frame.Origin);
    }

    [Fact]
    public void Solve_ContradictoryHardClaims_ReturnsNLG303CitingBothConstraints()
    {
        var a = new ObjectDef("a", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 2, ["y"] = 2, ["z"] = 2 }, null, Span(1));
        var b = new ObjectDef("b", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 2, ["y"] = 2, ["z"] = 2 }, null, Span(2));
        var s = new ObjectDef("s", PrimitiveKind.Sphere, new Dictionary<string, double> { ["radius"] = 1 }, null, Span(3));
        var onTop = new ConstraintDef(ConstraintKind.OnTopOf, "s", "a", null, 0, null, Span(3));
        var atCenter = new ConstraintDef(ConstraintKind.AtCenterOf, "s", "b", null, 0, null, Span(4));
        var scene = new SceneIr(new[] { a, b, s }, Array.Empty<LayoutDef>(), new[] { onTop, atCenter }, null);

        var result = ConstraintSolver.Solve(scene);

        Assert.False(result.IsSuccess);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("NLG303", diagnostic.Code);
        Assert.Contains("line 3", diagnostic.Message);
        Assert.Contains("line 4", diagnostic.Message);
    }

    [Fact]
    public void Solve_SoftDefaultsNeverConflictWithLaterHardClaims()
    {
        var a = new ObjectDef("a", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 2, ["y"] = 2, ["z"] = 2 }, null, Span(1));
        var c = new ObjectDef("c", PrimitiveKind.Box, new Dictionary<string, double> { ["x"] = 4, ["y"] = 2, ["z"] = 2 }, null, Span(2));
        var s = new ObjectDef("s", PrimitiveKind.Sphere, new Dictionary<string, double> { ["radius"] = 1 }, null, Span(3));
        var onTop = new ConstraintDef(ConstraintKind.OnTopOf, "s", "a", null, 0, null, Span(4));
        var alignedX = new ConstraintDef(ConstraintKind.AlignedWith, "s", "c", null, 0, Axis.X, Span(5));
        var scene = new SceneIr(new[] { a, c, s }, Array.Empty<LayoutDef>(), new[] { onTop, alignedX }, null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Vec3(4, 0, 2), result.Value.Primitives[2].Frame.Origin);
    }
}
