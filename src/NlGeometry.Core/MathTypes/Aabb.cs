namespace NlGeometry.Core.MathTypes;

public readonly record struct Aabb(Vec3 Min, Vec3 Max)
{
    public Vec3 Center => (Min + Max) * 0.5;

    public Vec3 Size => Max - Min;

    public static Aabb FromCenterSize(Vec3 center, Vec3 size)
    {
        var half = size * 0.5;
        return new Aabb(center - half, center + half);
    }

    public Aabb Union(Aabb other) => new(
        new Vec3(Math.Min(Min.X, other.Min.X), Math.Min(Min.Y, other.Min.Y), Math.Min(Min.Z, other.Min.Z)),
        new Vec3(Math.Max(Max.X, other.Max.X), Math.Max(Max.Y, other.Max.Y), Math.Max(Max.Z, other.Max.Z)));

    public bool Contains(Aabb inner) =>
        inner.Min.X >= Min.X && inner.Min.Y >= Min.Y && inner.Min.Z >= Min.Z &&
        inner.Max.X <= Max.X && inner.Max.Y <= Max.Y && inner.Max.Z <= Max.Z;

    public Aabb Translated(Vec3 d) => new(Min + d, Max + d);
}
