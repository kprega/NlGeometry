using NlGeometry.Core.Ir;
using NlGeometry.Core.MathTypes;
using NlGeometry.Core.Solving;
using Xunit;

namespace NlGeometry.Core.Tests.Solving;

public class ConstraintSolverLayoutTests
{
    private static readonly TextSpan Span = new TextSpan(1, 1, 1, 1);

    private static void AssertVec3(Vec3 expected, Vec3 actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Y, actual.Y, 6);
        Assert.Equal(expected.Z, actual.Z, 6);
    }

    [Fact]
    public void Solve_LinearLayoutOfThreeSpheres_PlacesNamedMembersAndGroup()
    {
        var sphere = new ObjectDef("s", PrimitiveKind.Sphere,
            new Dictionary<string, double> { ["radius"] = 1 }, null, Span);
        var row = new LayoutDef("row", LayoutKind.Linear, "s", 3,
            new LayoutParams(Spacing: 1, SpacingX: null, SpacingY: null, Rows: null, Cols: null,
                Radius: null, StartAngleDeg: null, OrientRadial: false, Scale: null, Direction: Direction.PosX),
            Span);
        var scene = new SceneIr(new[] { sphere }, new[] { row }, System.Array.Empty<ConstraintDef>(), null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        var names = result.Value.Primitives.Select(p => p.Name).ToList();
        Assert.Equal(new[] { "s_0", "s_1", "s_2" }, names);
        Assert.All(result.Value.Primitives, p =>
        {
            Assert.Equal("row", p.GroupId);
            Assert.Equal("row", p.Role);
            Assert.Equal(PrimitiveKind.Sphere, p.Kind);
            Assert.Equal(1.0, p.Dimensions["radius"], 6);
        });
        AssertVec3(new Vec3(-3, 0, 0), result.Value.Primitives[0].Frame.Origin);
        AssertVec3(new Vec3(0, 0, 0), result.Value.Primitives[1].Frame.Origin);
        AssertVec3(new Vec3(3, 0, 0), result.Value.Primitives[2].Frame.Origin);

        var group = Assert.Single(result.Value.Groups);
        Assert.Equal("row", group.Id);
        Assert.Equal("row", group.Role);
        Assert.Equal(new[] { "s_0", "s_1", "s_2" }, group.MemberNames);
    }

    [Fact]
    public void Solve_StackedLayoutWithScale_ShrinksMemberDimensionsAndStacksHeights()
    {
        var sphere = new ObjectDef("ball", PrimitiveKind.Sphere,
            new Dictionary<string, double> { ["radius"] = 2 }, null, Span);
        var stack = new LayoutDef("stack", LayoutKind.Stacked, "ball", 3,
            new LayoutParams(Spacing: 0, SpacingX: null, SpacingY: null, Rows: null, Cols: null,
                Radius: null, StartAngleDeg: null, OrientRadial: false, Scale: 0.5, Direction: null),
            Span);
        var scene = new SceneIr(new[] { sphere }, new[] { stack }, System.Array.Empty<ConstraintDef>(), null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        var members = result.Value.Primitives;
        Assert.Equal(3, members.Count);
        Assert.Equal(2.0, members[0].Dimensions["radius"], 6);
        Assert.Equal(1.0, members[1].Dimensions["radius"], 6);
        Assert.Equal(0.5, members[2].Dimensions["radius"], 6);
        AssertVec3(new Vec3(0, 0, 0), members[0].Frame.Origin);
        AssertVec3(new Vec3(0, 0, 4), members[1].Frame.Origin);
        AssertVec3(new Vec3(0, 0, 6), members[2].Frame.Origin);
    }

    [Fact]
    public void Solve_RadialOrientedLayout_YawsMemberFramesAboutOwnBaseCenter()
    {
        var box = new ObjectDef("post", PrimitiveKind.Box,
            new Dictionary<string, double> { ["x"] = 1, ["y"] = 1, ["z"] = 1 }, null, Span);
        var ring = new LayoutDef("ring", LayoutKind.Radial, "post", 4,
            new LayoutParams(Spacing: null, SpacingX: null, SpacingY: null, Rows: null, Cols: null,
                Radius: 5, StartAngleDeg: 0, OrientRadial: true, Scale: null, Direction: null),
            Span);
        var scene = new SceneIr(new[] { box }, new[] { ring }, System.Array.Empty<ConstraintDef>(), null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        var member1 = result.Value.Primitives[1];
        AssertVec3(new Vec3(0, 5, 0), member1.Frame.Origin);
        var theta = System.Math.PI / 2;
        Assert.Equal(System.Math.Cos(theta), member1.Frame.XAxis.X, 6);
        Assert.Equal(System.Math.Sin(theta), member1.Frame.XAxis.Y, 6);
    }

    [Fact]
    public void Solve_GridOfCubesOnTopOfBox_CentersGridAndRestsOnBoxTop()
    {
        var baseBox = new ObjectDef("base", PrimitiveKind.Box,
            new Dictionary<string, double> { ["x"] = 20, ["y"] = 20, ["z"] = 1 }, null, Span);
        var cube = new ObjectDef("cube", PrimitiveKind.Box,
            new Dictionary<string, double> { ["x"] = 1, ["y"] = 1, ["z"] = 1 }, null, Span);
        var grid = new LayoutDef("grid", LayoutKind.Grid, "cube", 9,
            new LayoutParams(Spacing: null, SpacingX: 2, SpacingY: 2, Rows: 3, Cols: 3,
                Radius: null, StartAngleDeg: null, OrientRadial: false, Scale: null, Direction: null),
            Span);
        var onTop = new ConstraintDef(ConstraintKind.OnTopOf, "grid", "base", null, 0, null, Span);
        var scene = new SceneIr(new[] { baseBox, cube }, new[] { grid }, new[] { onTop }, null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        var members = result.Value.Primitives.Where(p => p.GroupId == "grid").ToList();
        Assert.Equal(9, members.Count);
        Assert.All(members, m => Assert.Equal(1.0, m.Frame.Origin.Z, 6));
        AssertVec3(new Vec3(-3, -3, 1), members[0].Frame.Origin);
        AssertVec3(new Vec3(0, 0, 1), members[4].Frame.Origin);
        AssertVec3(new Vec3(3, 3, 1), members[8].Frame.Origin);
    }

    [Fact]
    public void Solve_LayoutBesideAnotherObject_PositionsUnitAndMembersTogether()
    {
        var anchor = new ObjectDef("anchor", PrimitiveKind.Box,
            new Dictionary<string, double> { ["x"] = 4, ["y"] = 4, ["z"] = 2 }, null, Span);
        var sphere = new ObjectDef("ball", PrimitiveKind.Sphere,
            new Dictionary<string, double> { ["radius"] = 1 }, null, Span);
        var row = new LayoutDef("row", LayoutKind.Linear, "ball", 2,
            new LayoutParams(Spacing: 1, SpacingX: null, SpacingY: null, Rows: null, Cols: null,
                Radius: null, StartAngleDeg: null, OrientRadial: false, Scale: null, Direction: Direction.PosX),
            Span);
        var beside = new ConstraintDef(ConstraintKind.Beside, "row", "anchor", Direction.PosX, 0, null, Span);
        var scene = new SceneIr(new[] { anchor, sphere }, new[] { row }, new[] { beside }, null);

        var result = ConstraintSolver.Solve(scene);

        Assert.True(result.IsSuccess);
        var members = result.Value.Primitives.Where(p => p.GroupId == "row").ToList();
        AssertVec3(new Vec3(3, 0, 0), members[0].Frame.Origin);
        AssertVec3(new Vec3(6, 0, 0), members[1].Frame.Origin);
        var group = Assert.Single(result.Value.Groups, g => g.Id == "row");
        Assert.Equal(new[] { "ball_0", "ball_1" }, group.MemberNames);
    }

    [Fact]
    public void Solve_TwoHardClaimsOnLayoutSubject_ReturnsContradiction()
    {
        var ref1 = new ObjectDef("ref1", PrimitiveKind.Box,
            new Dictionary<string, double> { ["x"] = 4, ["y"] = 4, ["z"] = 2 }, null, Span);
        var ref2 = new ObjectDef("ref2", PrimitiveKind.Box,
            new Dictionary<string, double> { ["x"] = 4, ["y"] = 4, ["z"] = 2 }, null, Span);
        var sphere = new ObjectDef("ball", PrimitiveKind.Sphere,
            new Dictionary<string, double> { ["radius"] = 1 }, null, Span);
        var row = new LayoutDef("row", LayoutKind.Linear, "ball", 2,
            new LayoutParams(Spacing: 1, SpacingX: null, SpacingY: null, Rows: null, Cols: null,
                Radius: null, StartAngleDeg: null, OrientRadial: false, Scale: null, Direction: Direction.PosX),
            Span);
        var span1 = new TextSpan(3, 1, 3, 30);
        var span2 = new TextSpan(4, 1, 4, 30);
        var onTop = new ConstraintDef(ConstraintKind.OnTopOf, "row", "ref1", null, 0, null, span1);
        var atCenter = new ConstraintDef(ConstraintKind.AtCenterOf, "row", "ref2", null, 0, null, span2);
        var scene = new SceneIr(new[] { ref1, ref2, sphere }, new[] { row }, new[] { onTop, atCenter }, null);

        var result = ConstraintSolver.Solve(scene);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Diagnostics, d => d.Code == "NLG303" && d.Severity == DiagnosticSeverity.Error);
    }
}
