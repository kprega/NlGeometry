namespace NlGeometry.Core.MathTypes;

public readonly record struct Frame(Vec3 Origin, Vec3 XAxis, Vec3 YAxis, Vec3 ZAxis)
{
    public static Frame World { get; } = new(Vec3.Zero, Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ);

    public Frame Translated(Vec3 d) => new(Origin + d, XAxis, YAxis, ZAxis);

    public Frame RotatedZ(double radians)
    {
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return new Frame(
            Origin,
            RotateAroundWorldZ(XAxis, cos, sin),
            RotateAroundWorldZ(YAxis, cos, sin),
            RotateAroundWorldZ(ZAxis, cos, sin));
    }

    private static Vec3 RotateAroundWorldZ(Vec3 v, double cos, double sin) =>
        new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos, v.Z);
}
