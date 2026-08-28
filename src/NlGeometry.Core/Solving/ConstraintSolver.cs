namespace NlGeometry.Core.Solving;

using NlGeometry.Core.Ir;
using NlGeometry.Core.Layouts;
using NlGeometry.Core.MathTypes;
using System;
using System.Collections.Generic;
using System.Linq;

public static class ConstraintSolver
{
    public static Result<ResolvedScene> Solve(SceneIr scene)
    {
        var order = DependencyGraph.TopologicalOrder(scene);
        if (!order.IsSuccess)
        {
            return Result<ResolvedScene>.Fail(order.Diagnostics);
        }

        var objectsById = scene.Objects.ToDictionary(o => o.Id);
        var layoutsById = scene.Layouts.ToDictionary(l => l.Id);
        var constraintsBySubject = scene.Constraints
            .GroupBy(c => c.SubjectId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var units = new Dictionary<string, UnitState>();
        var layoutUnits = new Dictionary<string, LayoutUnitInfo>();
        foreach (var id in order.Value)
        {
            if (objectsById.TryGetValue(id, out var objDef))
            {
                units[id] = new UnitState { Id = id, LocalBox = LocalBox(objDef), Position = Vec3.Zero };
            }
            else if (layoutsById.TryGetValue(id, out var layoutDef))
            {
                var member = objectsById[layoutDef.MemberId];
                var memberBox = LocalBox(member);
                var expandResult = LayoutExpander.Expand(layoutDef, memberBox);
                if (!expandResult.IsSuccess)
                {
                    return Result<ResolvedScene>.Fail(expandResult.Diagnostics);
                }

                var placements = expandResult.Value;
                Aabb? composite = null;
                foreach (var placement in placements)
                {
                    var placedBox = ScaledLocalBox(memberBox, placement.ScaleFactor).Translated(placement.Offset);
                    composite = composite is null ? placedBox : composite.Value.Union(placedBox);
                }

                units[id] = new UnitState { Id = id, LocalBox = composite!.Value, Position = Vec3.Zero };
                layoutUnits[id] = new LayoutUnitInfo { Layout = layoutDef, Member = member, Placements = placements };
            }
        }

        var diagnostics = new List<Diagnostic>();
        Vec3? previousRootWorldMax = null;

        foreach (var id in order.Value)
        {
            var unit = units[id];

            if (!constraintsBySubject.TryGetValue(id, out var constraints) || constraints.Count == 0)
            {
                if (previousRootWorldMax is { } prevMax)
                {
                    unit.Position = unit.Position with { X = prevMax.X + 1 - unit.LocalBox.Min.X };
                }
                previousRootWorldMax = unit.LocalBox.Translated(unit.Position).Max;
                continue;
            }

            foreach (var constraint in constraints)
            {
                var refUnit = units[constraint.ReferenceId];
                var refWorldBox = refUnit.LocalBox.Translated(refUnit.Position);
                var localCenter = unit.LocalBox.Center;

                switch (constraint.Kind)
                {
                    case ConstraintKind.OnTopOf:
                        if (!TryClaim(unit, Axis.Z, constraint, diagnostics)) break;
                        SetAxis(unit, Axis.Z, refWorldBox.Max.Z - unit.LocalBox.Min.Z);
                        SoftCenter(unit, Axis.X, refWorldBox);
                        SoftCenter(unit, Axis.Y, refWorldBox);
                        break;

                    case ConstraintKind.Beside:
                        var direction = constraint.Direction ?? Direction.PosX;
                        var axis = AxisOf(direction);
                        if (!TryClaim(unit, axis, constraint, diagnostics)) break;
                        ApplyBeside(unit, axis, direction, refWorldBox, constraint.Gap);
                        foreach (var other in OtherAxes(axis))
                        {
                            SoftCenter(unit, other, refWorldBox);
                        }
                        break;

                    case ConstraintKind.Inside:
                        if (unit.LocalBox.Size.X > refWorldBox.Size.X ||
                            unit.LocalBox.Size.Y > refWorldBox.Size.Y ||
                            unit.LocalBox.Size.Z > refWorldBox.Size.Z)
                        {
                            diagnostics.Add(new Diagnostic(
                                DiagnosticCodes.InsideDoesNotFit,
                                DiagnosticSeverity.Error,
                                DiagnosticCategory.Semantic,
                                constraint.Span,
                                $"'{constraint.SubjectId}' ({FormatSize(unit.LocalBox.Size)}) does not fit inside '{constraint.ReferenceId}' ({FormatSize(refWorldBox.Size)})"));
                            return Result<ResolvedScene>.Fail(diagnostics);
                        }
                        if (!TryClaim(unit, Axis.X, constraint, diagnostics)) break;
                        if (!TryClaim(unit, Axis.Y, constraint, diagnostics)) break;
                        if (!TryClaim(unit, Axis.Z, constraint, diagnostics)) break;
                        unit.Position = refWorldBox.Center - localCenter;
                        break;

                    case ConstraintKind.AtCenterOf:
                        if (!TryClaim(unit, Axis.X, constraint, diagnostics)) break;
                        if (!TryClaim(unit, Axis.Y, constraint, diagnostics)) break;
                        if (!TryClaim(unit, Axis.Z, constraint, diagnostics)) break;
                        unit.Position = refWorldBox.Center - localCenter;
                        break;

                    case ConstraintKind.AlignedWith:
                        var alignAxis = constraint.Axis ?? Axis.X;
                        if (!TryClaim(unit, alignAxis, constraint, diagnostics)) break;
                        SetAxis(unit, alignAxis, GetAxis(refWorldBox.Center, alignAxis) - GetAxis(localCenter, alignAxis));
                        break;
                }
            }

            if (diagnostics.Count > 0)
            {
                return Result<ResolvedScene>.Fail(diagnostics);
            }
        }

        var primitives = new List<PlacedPrimitive>();
        var groups = new List<SceneGroup>();
        foreach (var id in order.Value)
        {
            var unit = units[id];
            if (objectsById.TryGetValue(id, out var objDef))
            {
                primitives.Add(new PlacedPrimitive(objDef.Id, objDef.Kind, objDef.Dimensions,
                    Frame.World.Translated(unit.Position), objDef.Color, "", objDef.Id));
            }
            else if (layoutUnits.TryGetValue(id, out var info))
            {
                var memberNames = new List<string>();
                for (var i = 0; i < info.Placements.Count; i++)
                {
                    var placement = info.Placements[i];
                    var name = $"{info.Member.Id}_{i}";
                    var dims = info.Member.Dimensions.ToDictionary(kv => kv.Key, kv => kv.Value * placement.ScaleFactor);
                    var worldPosition = unit.Position + placement.Offset;
                    var frame = placement.YawRadians == 0
                        ? Frame.World.Translated(worldPosition)
                        : Frame.World.RotatedZ(placement.YawRadians).Translated(worldPosition);

                    primitives.Add(new PlacedPrimitive(name, info.Member.Kind, dims, frame,
                        info.Member.Color, info.Layout.Id, info.Layout.Id));
                    memberNames.Add(name);
                }

                groups.Add(new SceneGroup(info.Layout.Id, info.Layout.Id, memberNames));
            }
        }

        return Result<ResolvedScene>.Ok(new ResolvedScene(primitives, groups));
    }

    internal static Aabb LocalBox(ObjectDef def)
    {
        var d = def.Dimensions;
        return def.Kind switch
        {
            PrimitiveKind.Sphere => new Aabb(new Vec3(-d["radius"], -d["radius"], 0), new Vec3(d["radius"], d["radius"], 2 * d["radius"])),
            PrimitiveKind.Box => new Aabb(new Vec3(-d["x"] / 2, -d["y"] / 2, 0), new Vec3(d["x"] / 2, d["y"] / 2, d["z"])),
            PrimitiveKind.Cylinder => new Aabb(new Vec3(-d["radius"], -d["radius"], 0), new Vec3(d["radius"], d["radius"], d["height"])),
            PrimitiveKind.Cone => new Aabb(new Vec3(-d["radius"], -d["radius"], 0), new Vec3(d["radius"], d["radius"], d["height"])),
            PrimitiveKind.Plane => new Aabb(new Vec3(-d["x"] / 2, -d["y"] / 2, 0), new Vec3(d["x"] / 2, d["y"] / 2, 0)),
            _ => throw new NotSupportedException($"unknown primitive kind {def.Kind}")
        };
    }

    private static Aabb ScaledLocalBox(Aabb box, double factor) =>
        new Aabb(box.Min * factor, box.Max * factor);

    private sealed class LayoutUnitInfo
    {
        public LayoutDef Layout = null!;
        public ObjectDef Member = null!;
        public IReadOnlyList<MemberPlacement> Placements = null!;
    }

    private static bool TryClaim(UnitState unit, Axis axis, ConstraintDef constraint, List<Diagnostic> diagnostics)
    {
        if (unit.HardClaims.Contains(axis))
        {
            var prior = unit.ClaimSource(axis)!;
            diagnostics.Add(new Diagnostic(
                DiagnosticCodes.ContradictoryConstraints,
                DiagnosticSeverity.Error,
                DiagnosticCategory.Semantic,
                constraint.Span,
                $"'{constraint.SubjectId}' has contradictory constraints on axis {axis}: {prior.Kind} (line {prior.Span.StartLine}) vs {constraint.Kind} (line {constraint.Span.StartLine})"));
            return false;
        }
        unit.HardClaims.Add(axis);
        unit.ClaimSources[axis] = constraint;
        return true;
    }

    private static void SoftCenter(UnitState unit, Axis axis, Aabb refWorldBox)
    {
        if (unit.HardClaims.Contains(axis)) return;
        SetAxis(unit, axis, GetAxis(refWorldBox.Center, axis) - GetAxis(unit.LocalBox.Center, axis));
    }

    private static void ApplyBeside(UnitState unit, Axis axis, Direction direction, Aabb refWorldBox, double gap)
    {
        double value = direction switch
        {
            Direction.PosX => refWorldBox.Max.X + gap - unit.LocalBox.Min.X,
            Direction.NegX => refWorldBox.Min.X - gap - unit.LocalBox.Max.X,
            Direction.PosY => refWorldBox.Max.Y + gap - unit.LocalBox.Min.Y,
            Direction.NegY => refWorldBox.Min.Y - gap - unit.LocalBox.Max.Y,
            Direction.PosZ => refWorldBox.Max.Z + gap - unit.LocalBox.Min.Z,
            Direction.NegZ => refWorldBox.Min.Z - gap - unit.LocalBox.Max.Z,
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
        SetAxis(unit, axis, value);
    }

    private static Axis AxisOf(Direction direction) => direction switch
    {
        Direction.PosX or Direction.NegX => Axis.X,
        Direction.PosY or Direction.NegY => Axis.Y,
        Direction.PosZ or Direction.NegZ => Axis.Z,
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    private static IEnumerable<Axis> OtherAxes(Axis axis) =>
        new[] { Axis.X, Axis.Y, Axis.Z }.Where(a => a != axis);

    private static double GetAxis(Vec3 v, Axis axis) => axis switch
    {
        Axis.X => v.X,
        Axis.Y => v.Y,
        Axis.Z => v.Z,
        _ => throw new ArgumentOutOfRangeException(nameof(axis))
    };

    private static void SetAxis(UnitState unit, Axis axis, double value)
    {
        unit.Position = axis switch
        {
            Axis.X => unit.Position with { X = value },
            Axis.Y => unit.Position with { Y = value },
            Axis.Z => unit.Position with { Z = value },
            _ => throw new ArgumentOutOfRangeException(nameof(axis))
        };
    }

    private static string FormatSize(Vec3 size) => $"{size.X:0.###}x{size.Y:0.###}x{size.Z:0.###}";

    internal sealed class UnitState
    {
        public string Id = "";
        public Aabb LocalBox;
        public Vec3 Position;
        public HashSet<Axis> HardClaims = new();
        public Dictionary<Axis, ConstraintDef> ClaimSources = new();
        public ConstraintDef? ClaimSource(Axis a) => ClaimSources.TryGetValue(a, out var c) ? c : null;
    }
}
