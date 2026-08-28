using NlGeometry.Core.MathTypes;
using Xunit;

namespace NlGeometry.Core.Tests.MathTypes;

public class FrameTests
{
    private static void AssertVec3Equal(Vec3 expected, Vec3 actual, int precision = 10)
    {
        Assert.Equal(expected.X, actual.X, precision);
        Assert.Equal(expected.Y, actual.Y, precision);
        Assert.Equal(expected.Z, actual.Z, precision);
    }

    [Fact]
    public void World_IsOriginWithStandardBasis()
    {
        var f = Frame.World;
        Assert.Equal(Vec3.Zero, f.Origin);
        Assert.Equal(Vec3.UnitX, f.XAxis);
        Assert.Equal(Vec3.UnitY, f.YAxis);
        Assert.Equal(Vec3.UnitZ, f.ZAxis);
    }

    [Fact]
    public void Translated_MovesOriginOnly_AxesUnchanged()
    {
        var f = Frame.World.Translated(new Vec3(5, -2, 1));
        Assert.Equal(new Vec3(5, -2, 1), f.Origin);
        Assert.Equal(Vec3.UnitX, f.XAxis);
        Assert.Equal(Vec3.UnitY, f.YAxis);
        Assert.Equal(Vec3.UnitZ, f.ZAxis);
    }

    [Fact]
    public void Translated_IsAdditive()
    {
        var f = Frame.World.Translated(new Vec3(1, 0, 0)).Translated(new Vec3(0, 1, 0));
        Assert.Equal(new Vec3(1, 1, 0), f.Origin);
    }

    [Fact]
    public void RotatedZ_ByNinetyDegrees_RotatesXAndYAxes()
    {
        var f = Frame.World.RotatedZ(Math.PI / 2);
        AssertVec3Equal(new Vec3(0, 1, 0), f.XAxis);
        AssertVec3Equal(new Vec3(-1, 0, 0), f.YAxis);
        AssertVec3Equal(Vec3.UnitZ, f.ZAxis);
    }

    [Fact]
    public void RotatedZ_ByZero_LeavesAxesUnchanged()
    {
        var f = Frame.World.RotatedZ(0);
        AssertVec3Equal(Vec3.UnitX, f.XAxis);
        AssertVec3Equal(Vec3.UnitY, f.YAxis);
        AssertVec3Equal(Vec3.UnitZ, f.ZAxis);
    }

    [Fact]
    public void RotatedZ_PreservesOrigin()
    {
        var f = Frame.World.Translated(new Vec3(3, 4, 5)).RotatedZ(Math.PI / 4);
        Assert.Equal(new Vec3(3, 4, 5), f.Origin);
    }
}
