namespace NlGeometry.Core.Ir;

public enum PrimitiveKind { Sphere, Box, Cylinder, Cone, Plane }

public enum LayoutKind { Linear, Grid, Radial, Stacked }

public enum ConstraintKind { OnTopOf, Beside, Inside, AtCenterOf, AlignedWith }

public enum Axis { X, Y, Z }

public enum Direction { PosX, NegX, PosY, NegY, PosZ, NegZ }

public sealed record ColorSpec(byte R, byte G, byte B, string? Name);

public sealed record ObjectDef(
    string Id,
    PrimitiveKind Kind,
    IReadOnlyDictionary<string, double> Dimensions,
    ColorSpec? Color,
    TextSpan Span);

public sealed record LayoutParams(
    double? Spacing,
    double? SpacingX,
    double? SpacingY,
    int? Rows,
    int? Cols,
    double? Radius,
    double? StartAngleDeg,
    bool OrientRadial,
    double? Scale,
    Direction? Direction);

public sealed record LayoutDef(
    string Id,
    LayoutKind Kind,
    string MemberId,
    int Count,
    LayoutParams Params,
    TextSpan Span);

public sealed record ConstraintDef(
    ConstraintKind Kind,
    string SubjectId,
    string ReferenceId,
    Direction? Direction,
    double Gap,
    Axis? Axis,
    TextSpan Span);

public sealed record SceneIr(
    IReadOnlyList<ObjectDef> Objects,
    IReadOnlyList<LayoutDef> Layouts,
    IReadOnlyList<ConstraintDef> Constraints,
    string? UnsupportedReason);
