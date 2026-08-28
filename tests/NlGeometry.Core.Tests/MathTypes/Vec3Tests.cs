using NlGeometry.Core.MathTypes;
using Xunit;

namespace NlGeometry.Core.Tests.MathTypes;

public class Vec3Tests
{
    [Fact]
    public void Addition_AddsComponentwise()
    {
        var a = new Vec3(1, 2, 3);
        var b = new Vec3(10, 20, 30);
        Assert.Equal(new Vec3(11, 22, 33), a + b);
    }

    [Fact]
    public void Subtraction_SubtractsComponentwise()
    {
        var a = new Vec3(10, 20, 30);
        var b = new Vec3(1, 2, 3);
        Assert.Equal(new Vec3(9, 18, 27), a - b);
    }

    [Fact]
    public void UnaryNegation_NegatesComponentwise()
    {
        var a = new Vec3(1, -2, 3);
        Assert.Equal(new Vec3(-1, 2, -3), -a);
    }

    [Fact]
    public void ScalarMultiplication_ScalesComponentwise_BothOperandOrders()
    {
        var a = new Vec3(1, 2, 3);
        Assert.Equal(new Vec3(2, 4, 6), a * 2);
        Assert.Equal(new Vec3(2, 4, 6), 2 * a);
    }

    [Fact]
    public void Dot_ComputesScalarProduct()
    {
        var a = new Vec3(1, 2, 3);
        var b = new Vec3(4, -5, 6);
        Assert.Equal(1 * 4 + 2 * -5 + 3 * 6, a.Dot(b));
    }

    [Fact]
    public void Cross_ComputesRightHandedProduct()
    {
        Assert.Equal(Vec3.UnitZ, Vec3.UnitX.Cross(Vec3.UnitY));
        Assert.Equal(Vec3.UnitX, Vec3.UnitY.Cross(Vec3.UnitZ));
        Assert.Equal(Vec3.UnitY, Vec3.UnitZ.Cross(Vec3.UnitX));
    }

    [Fact]
    public void Length_ComputesEuclideanNorm()
    {
        var a = new Vec3(3, 4, 0);
        Assert.Equal(5, a.Length, 10);
    }

    [Fact]
    public void Unit_ScalesToLengthOne()
    {
        var a = new Vec3(3, 4, 0);
        var u = a.Unit;
        Assert.Equal(0.6, u.X, 10);
        Assert.Equal(0.8, u.Y, 10);
        Assert.Equal(0.0, u.Z, 10);
        Assert.Equal(1.0, u.Length, 10);
    }

    [Fact]
    public void Unit_OfZeroVector_ReturnsZero()
    {
        Assert.Equal(Vec3.Zero, Vec3.Zero.Unit);
    }

    [Fact]
    public void StaticConstants_HaveExpectedComponents()
    {
        Assert.Equal(new Vec3(0, 0, 0), Vec3.Zero);
        Assert.Equal(new Vec3(1, 0, 0), Vec3.UnitX);
        Assert.Equal(new Vec3(0, 1, 0), Vec3.UnitY);
        Assert.Equal(new Vec3(0, 0, 1), Vec3.UnitZ);
    }

    [Fact]
    public void ToString_ReturnsCoordinateTriple()
    {
        var v = new Vec3(3, 4, 0);
        Assert.Equal("(3, 4, 0)", v.ToString());
    }

    [Fact]
    public void ToString_OfFrameAndAabb_DoesNotRecurse()
    {
        var frame = new Frame(Vec3.Zero, Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ);
        var frameStr = frame.ToString();
        Assert.NotEmpty(frameStr);

        var aabb = new Aabb(Vec3.Zero, Vec3.UnitX);
        var aabbStr = aabb.ToString();
        Assert.NotEmpty(aabbStr);
    }
}
