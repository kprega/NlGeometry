using NlGeometry.Core.Ir;
using NlGeometry.Core.MathTypes;

namespace NlGeometry.Core.Layouts;

public sealed record MemberPlacement(Vec3 Offset, double YawRadians, double ScaleFactor);

public static class LayoutExpander
{
    public static Result<IReadOnlyList<MemberPlacement>> Expand(LayoutDef layout, Aabb memberBox) =>
        layout.Kind switch
        {
            LayoutKind.Linear => ExpandLinear(layout, memberBox),
            LayoutKind.Grid => ExpandGrid(layout, memberBox),
            LayoutKind.Radial => ExpandRadial(layout, memberBox),
            LayoutKind.Stacked => ExpandStacked(layout, memberBox),
            _ => throw new ArgumentOutOfRangeException(nameof(layout), layout.Kind, "Unknown layout kind")
        };

    private static Result<IReadOnlyList<MemberPlacement>> ExpandLinear(LayoutDef layout, Aabb memberBox)
    {
        int n = layout.Count;
        double spacing = layout.Params.Spacing ?? 1.0;
        Vec3 dir = DirectionVector(layout.Params.Direction ?? Direction.PosX);
        double extent = Math.Abs(dir.X) * memberBox.Size.X
                       + Math.Abs(dir.Y) * memberBox.Size.Y
                       + Math.Abs(dir.Z) * memberBox.Size.Z;
        double step = extent + spacing;
        double centerIndex = (n - 1) / 2.0;

        var placements = new List<MemberPlacement>(n);
        for (int i = 0; i < n; i++)
        {
            double d = (i - centerIndex) * step;
            placements.Add(new MemberPlacement(dir * d, 0.0, 1.0));
        }
        return Result<IReadOnlyList<MemberPlacement>>.Ok(placements);
    }

    private static Result<IReadOnlyList<MemberPlacement>> ExpandGrid(LayoutDef layout, Aabb memberBox)
    {
        int? rows = layout.Params.Rows;
        int? cols = layout.Params.Cols;
        if (rows is null || cols is null || rows.Value * cols.Value != layout.Count)
        {
            return Result<IReadOnlyList<MemberPlacement>>.Fail(new Diagnostic(
                DiagnosticCodes.InvalidValue, DiagnosticSeverity.Error, DiagnosticCategory.Semantic, layout.Span,
                $"Grid layout '{layout.Id}' requires rows*cols to equal count ({layout.Count}); got rows={FormatNullable(rows)}, cols={FormatNullable(cols)}."));
        }

        double spacingX = layout.Params.SpacingX ?? 1.0;
        double spacingY = layout.Params.SpacingY ?? 1.0;
        double stepX = memberBox.Size.X + spacingX;
        double stepY = memberBox.Size.Y + spacingY;
        double centerCol = (cols.Value - 1) / 2.0;
        double centerRow = (rows.Value - 1) / 2.0;

        var placements = new List<MemberPlacement>(layout.Count);
        for (int r = 0; r < rows.Value; r++)
        {
            for (int c = 0; c < cols.Value; c++)
            {
                double x = (c - centerCol) * stepX;
                double y = (r - centerRow) * stepY;
                placements.Add(new MemberPlacement(new Vec3(x, y, 0), 0.0, 1.0));
            }
        }
        return Result<IReadOnlyList<MemberPlacement>>.Ok(placements);
    }

    private static string FormatNullable(int? value) => value?.ToString() ?? "null";

    private static Result<IReadOnlyList<MemberPlacement>> ExpandRadial(LayoutDef layout, Aabb memberBox)
    {
        if (layout.Params.Radius is not { } radius)
        {
            return Result<IReadOnlyList<MemberPlacement>>.Fail(new Diagnostic(
                DiagnosticCodes.MissingRequiredField, DiagnosticSeverity.Error, DiagnosticCategory.Semantic, layout.Span,
                $"Radial layout '{layout.Id}' requires a 'radius' parameter."));
        }

        int n = layout.Count;
        double startAngleRad = (layout.Params.StartAngleDeg ?? 0.0) * Math.PI / 180.0;
        bool orient = layout.Params.OrientRadial;

        var placements = new List<MemberPlacement>(n);
        for (int i = 0; i < n; i++)
        {
            double theta = startAngleRad + (2.0 * Math.PI * i / n);
            var offset = new Vec3(radius * Math.Cos(theta), radius * Math.Sin(theta), 0);
            double yaw = orient ? theta : 0.0;
            placements.Add(new MemberPlacement(offset, yaw, 1.0));
        }
        return Result<IReadOnlyList<MemberPlacement>>.Ok(placements);
    }

    private static Result<IReadOnlyList<MemberPlacement>> ExpandStacked(LayoutDef layout, Aabb memberBox)
    {
        int n = layout.Count;
        double spacing = layout.Params.Spacing ?? 0.0;
        double scale = layout.Params.Scale ?? 1.0;
        double baseHeight = memberBox.Size.Z;

        var placements = new List<MemberPlacement>(n);
        double bottom = 0.0;
        for (int i = 0; i < n; i++)
        {
            double scaleFactor = Math.Pow(scale, i);
            double height = baseHeight * scaleFactor;
            // Offset is the translation of the member's local box (Min.Z = 0),
            // so Offset.Z is the member's bottom directly.
            placements.Add(new MemberPlacement(new Vec3(0, 0, bottom), 0.0, scaleFactor));
            bottom += height + spacing;
        }
        return Result<IReadOnlyList<MemberPlacement>>.Ok(placements);
    }

    private static Vec3 DirectionVector(Direction direction) => direction switch
    {
        Direction.PosX => new Vec3(1, 0, 0),
        Direction.NegX => new Vec3(-1, 0, 0),
        Direction.PosY => new Vec3(0, 1, 0),
        Direction.NegY => new Vec3(0, -1, 0),
        Direction.PosZ => new Vec3(0, 0, 1),
        Direction.NegZ => new Vec3(0, 0, -1),
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown direction")
    };
}
