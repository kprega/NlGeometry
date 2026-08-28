using NlGeometry.Core.MathTypes;
using Xunit;

namespace NlGeometry.Core.Tests.MathTypes;

public class AabbTests
{
    [Fact]
    public void Center_IsMidpointOfMinAndMax()
    {
        var box = new Aabb(new Vec3(-1, -2, -3), new Vec3(3, 4, 5));
        Assert.Equal(new Vec3(1, 1, 1), box.Center);
    }

    [Fact]
    public void Size_IsMaxMinusMin()
    {
        var box = new Aabb(new Vec3(-1, -2, -3), new Vec3(3, 4, 5));
        Assert.Equal(new Vec3(4, 6, 8), box.Size);
    }

    [Fact]
    public void FromCenterSize_ProducesMatchingMinAndMax()
    {
        var box = Aabb.FromCenterSize(new Vec3(10, 0, 0), new Vec3(2, 4, 6));
        Assert.Equal(new Vec3(9, -2, -3), box.Min);
        Assert.Equal(new Vec3(11, 2, 3), box.Max);
    }

    [Fact]
    public void Union_ExpandsToCoverBothBoxes()
    {
        var a = new Aabb(new Vec3(0, 0, 0), new Vec3(1, 1, 1));
        var b = new Aabb(new Vec3(-1, 0.5, 2), new Vec3(0.5, 3, 4));
        var u = a.Union(b);
        Assert.Equal(new Vec3(-1, 0, 0), u.Min);
        Assert.Equal(new Vec3(1, 3, 4), u.Max);
    }

    [Fact]
    public void Union_IsCommutative()
    {
        var a = new Aabb(new Vec3(0, 0, 0), new Vec3(1, 1, 1));
        var b = new Aabb(new Vec3(-1, 0.5, 2), new Vec3(0.5, 3, 4));
        Assert.Equal(a.Union(b), b.Union(a));
    }

    [Fact]
    public void Contains_TrueWhenInnerBoxFitsFully()
    {
        var outer = new Aabb(new Vec3(0, 0, 0), new Vec3(10, 10, 10));
        var inner = new Aabb(new Vec3(1, 1, 1), new Vec3(9, 9, 9));
        Assert.True(outer.Contains(inner));
    }

    [Fact]
    public void Contains_TrueWhenBoxesAreEqual()
    {
        var box = new Aabb(new Vec3(0, 0, 0), new Vec3(10, 10, 10));
        Assert.True(box.Contains(box));
    }

    [Fact]
    public void Contains_FalseWhenInnerBoxExtendsOutside()
    {
        var outer = new Aabb(new Vec3(0, 0, 0), new Vec3(10, 10, 10));
        var inner = new Aabb(new Vec3(-1, 1, 1), new Vec3(9, 9, 9));
        Assert.False(outer.Contains(inner));
    }

    [Fact]
    public void Translated_ShiftsMinAndMaxByOffset()
    {
        var box = new Aabb(new Vec3(0, 0, 0), new Vec3(2, 2, 2));
        var moved = box.Translated(new Vec3(5, -1, 3));
        Assert.Equal(new Vec3(5, -1, 3), moved.Min);
        Assert.Equal(new Vec3(7, 1, 5), moved.Max);
    }
}
