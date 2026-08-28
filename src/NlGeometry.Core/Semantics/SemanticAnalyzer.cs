using NlGeometry.Core.Ir;
using NlGeometry.Core.Parsing;
using System.Globalization;

namespace NlGeometry.Core.Semantics;

public static class SemanticAnalyzer
{
    public static Result<SceneIr> Analyze(JsonObject root)
    {
        if (root.Get("unsupported_request") is JsonString reasonNode)
        {
            return Result<SceneIr>.Fail(Error(DiagnosticCodes.UnsupportedRequest, reasonNode.Span,
                $"The requested scene is unsupported: {reasonNode.Value}"));
        }

        var diagnostics = new List<Diagnostic>();
        var knownIds = new HashSet<string>(StringComparer.Ordinal);

        var objects = new List<ObjectDef>();
        if (root.Get("objects") is JsonArray objectsArray)
        {
            foreach (var item in objectsArray.Items)
            {
                if (item is not JsonObject objNode) continue;
                var result = AnalyzeObject(objNode, knownIds);
                diagnostics.AddRange(result.Diagnostics);
                if (result.IsSuccess) objects.Add(result.Value);
            }
        }

        var layouts = new List<LayoutDef>();
        if (root.Get("layouts") is JsonArray layoutsArray)
        {
            foreach (var item in layoutsArray.Items)
            {
                if (item is not JsonObject layoutNode) continue;
                var result = AnalyzeLayout(layoutNode, knownIds);
                diagnostics.AddRange(result.Diagnostics);
                if (result.IsSuccess) layouts.Add(result.Value);
            }
        }

        long expandedCount = objects.Count + layouts.Sum(l => (long)l.Count);
        if (expandedCount > 500)
        {
            diagnostics.Add(Error(DiagnosticCodes.ObjectCapExceeded, root.Span,
                $"Scene expands to {expandedCount} objects, which exceeds the cap of 500."));
        }

        var constraints = new List<ConstraintDef>();
        if (root.Get("constraints") is JsonArray constraintsArray)
        {
            foreach (var item in constraintsArray.Items)
            {
                if (item is not JsonObject constraintNode) continue;
                var result = AnalyzeConstraint(constraintNode, knownIds);
                diagnostics.AddRange(result.Diagnostics);
                if (result.IsSuccess) constraints.Add(result.Value);
            }
        }

        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            return Result<SceneIr>.Fail(diagnostics);
        }

        return Result<SceneIr>.Ok(new SceneIr(objects, layouts, constraints, null), diagnostics);
    }

    private static Result<ObjectDef> AnalyzeObject(JsonObject node, HashSet<string> knownIds)
    {
        var diags = new List<Diagnostic>();

        var id = ReadRequiredString(node, "id", "objects[].id", diags);
        if (id is null) return Result<ObjectDef>.Fail(diags);

        if (!knownIds.Add(id))
        {
            diags.Add(Error(DiagnosticCodes.DuplicateId, node.Span, $"Duplicate id '{id}'."));
            return Result<ObjectDef>.Fail(diags);
        }

        var typeText = ReadRequiredString(node, "type", $"objects[id={id}].type", diags);
        if (typeText is null) return Result<ObjectDef>.Fail(diags);

        if (!TryParsePrimitiveKind(typeText, out var kind))
        {
            diags.Add(Error(DiagnosticCodes.UnknownKind, node.Get("type")!.Span,
                $"Unknown object type '{typeText}'. Supported types: box, cone, cylinder, plane, sphere."));
            return Result<ObjectDef>.Fail(diags);
        }

        var requiredDims = RequiredDimensionKeys(kind);
        var dimsNode = node.Get("dimensions") as JsonObject;
        if (dimsNode is null)
        {
            diags.Add(Error(DiagnosticCodes.MissingRequiredField, node.Span,
                $"objects[id={id}].dimensions is missing required field(s): {string.Join(", ", requiredDims)}."));
            return Result<ObjectDef>.Fail(diags);
        }

        var dimensions = new Dictionary<string, double>();
        var missing = new List<string>();
        foreach (var key in requiredDims)
        {
            if (dimsNode.Get(key) is JsonNumber num)
            {
                if (num.Value <= 0)
                {
                    diags.Add(Error(DiagnosticCodes.InvalidValue, num.Span,
                        $"objects[id={id}].dimensions.{key} must be positive; got {num.Value}."));
                }
                dimensions[key] = num.Value;
            }
            else
            {
                missing.Add(key);
            }
        }
        if (missing.Count > 0)
        {
            diags.Add(Error(DiagnosticCodes.MissingRequiredField, dimsNode.Span,
                $"objects[id={id}].dimensions is missing required field(s): {string.Join(", ", missing)}."));
        }
        if (diags.Count > 0) return Result<ObjectDef>.Fail(diags);

        ColorSpec? color = null;
        if (node.Get("color") is JsonString colorText)
        {
            var colorResult = ParseColor(colorText.Value, colorText.Span, id);
            if (!colorResult.IsSuccess) return Result<ObjectDef>.Fail(colorResult.Diagnostics);
            color = colorResult.Value;
        }

        return Result<ObjectDef>.Ok(new ObjectDef(id, kind, dimensions, color, node.Span));
    }

    private static Result<LayoutDef> AnalyzeLayout(JsonObject node, HashSet<string> knownIds)
    {
        var diags = new List<Diagnostic>();

        var id = ReadRequiredString(node, "id", "layouts[].id", diags);
        if (id is null) return Result<LayoutDef>.Fail(diags);

        if (!knownIds.Add(id))
        {
            diags.Add(Error(DiagnosticCodes.DuplicateId, node.Span, $"Duplicate id '{id}'."));
            return Result<LayoutDef>.Fail(diags);
        }

        var kindText = ReadRequiredString(node, "kind", $"layouts[id={id}].kind", diags);
        if (kindText is null) return Result<LayoutDef>.Fail(diags);

        if (!TryParseLayoutKind(kindText, out var kind))
        {
            diags.Add(Error(DiagnosticCodes.UnknownKind, node.Get("kind")!.Span,
                $"Unknown layout kind '{kindText}'. Supported kinds: grid, linear, radial, stacked."));
            return Result<LayoutDef>.Fail(diags);
        }

        var memberId = ReadRequiredString(node, "member", $"layouts[id={id}].member", diags);
        if (memberId is null) return Result<LayoutDef>.Fail(diags);

        var count = ReadRequiredInt(node, "count", $"layouts[id={id}].count", diags);
        if (count is null) return Result<LayoutDef>.Fail(diags);

        if (count.Value < 1)
        {
            diags.Add(Error(DiagnosticCodes.InvalidValue, node.Get("count")!.Span,
                $"layouts[id={id}].count must be at least 1; got {count.Value}."));
            return Result<LayoutDef>.Fail(diags);
        }

        var paramsNode = node.Get("params") as JsonObject;
        var layoutParamsResult = ParseLayoutParams(paramsNode, id, kind, count.Value);
        if (!layoutParamsResult.IsSuccess) return Result<LayoutDef>.Fail(layoutParamsResult.Diagnostics);

        return Result<LayoutDef>.Ok(new LayoutDef(id, kind, memberId, count.Value, layoutParamsResult.Value, node.Span));
    }

    private static Result<LayoutParams> ParseLayoutParams(JsonObject? node, string layoutId, LayoutKind kind, int count)
    {
        var spacing = ReadOptionalDouble(node, "spacing");
        var spacingX = ReadOptionalDouble(node, "spacing_x");
        var spacingY = ReadOptionalDouble(node, "spacing_y");

        var intDiags = new List<Diagnostic>();
        var rows = ReadOptionalInt(node, "rows", $"layouts[id={layoutId}].params.rows", intDiags);
        var cols = ReadOptionalInt(node, "cols", $"layouts[id={layoutId}].params.cols", intDiags);
        if (intDiags.Count > 0) return Result<LayoutParams>.Fail(intDiags);

        if (rows is < 1)
        {
            var span = (node?.Get("rows") as JsonNumber)?.Span ?? node?.Span;
            return Result<LayoutParams>.Fail(Error(DiagnosticCodes.InvalidValue, span,
                $"layouts[id={layoutId}].params.rows must be at least 1; got {rows}."));
        }
        if (cols is < 1)
        {
            var span = (node?.Get("cols") as JsonNumber)?.Span ?? node?.Span;
            return Result<LayoutParams>.Fail(Error(DiagnosticCodes.InvalidValue, span,
                $"layouts[id={layoutId}].params.cols must be at least 1; got {cols}."));
        }

        var radius = ReadOptionalDouble(node, "radius");
        var startAngle = ReadOptionalDouble(node, "start_angle_deg");
        var orientRadial = ReadOptionalBool(node, "orient_radial");
        var scale = ReadOptionalDouble(node, "scale");

        Direction? direction = null;
        if (node?.Get("direction") is JsonString dirText)
        {
            if (!TryParseDirection(dirText.Value, out direction))
            {
                return Result<LayoutParams>.Fail(Error(DiagnosticCodes.InvalidValue, dirText.Span,
                    $"layouts[id={layoutId}].params.direction '{dirText.Value}' is not a recognized direction (+x, -x, +y, -y, +z, -z)."));
            }
        }

        if (kind == LayoutKind.Grid)
        {
            if (rows is null || cols is null)
            {
                var missing = new List<string>();
                if (rows is null) missing.Add("rows");
                if (cols is null) missing.Add("cols");
                return Result<LayoutParams>.Fail(Error(DiagnosticCodes.MissingRequiredField, node?.Span,
                    $"layouts[id={layoutId}].params is missing required field(s) for a grid layout: {string.Join(", ", missing)}."));
            }
            if (rows.Value * cols.Value != count)
            {
                return Result<LayoutParams>.Fail(Error(DiagnosticCodes.InvalidValue, node!.Span,
                    $"layouts[id={layoutId}] is a {rows}x{cols} grid ({rows.Value * cols.Value} cells) but count is {count}."));
            }
        }

        if (kind == LayoutKind.Radial && radius is null)
        {
            return Result<LayoutParams>.Fail(Error(DiagnosticCodes.MissingRequiredField, node?.Span,
                $"layouts[id={layoutId}].params is missing required field 'radius' for a radial layout."));
        }

        return Result<LayoutParams>.Ok(new LayoutParams(
            spacing, spacingX, spacingY, rows, cols, radius, startAngle, orientRadial, scale, direction));
    }

    private static Result<ConstraintDef> AnalyzeConstraint(JsonObject node, IReadOnlySet<string> knownIds)
    {
        var diags = new List<Diagnostic>();

        var typeText = ReadRequiredString(node, "type", "constraints[].type", diags);
        if (typeText is null) return Result<ConstraintDef>.Fail(diags);

        if (!TryParseConstraintKind(typeText, out var kind))
        {
            diags.Add(Error(DiagnosticCodes.UnknownKind, node.Get("type")!.Span,
                $"Unknown constraint type '{typeText}'. Supported types: aligned_with, at_center_of, beside, inside, on_top_of."));
            return Result<ConstraintDef>.Fail(diags);
        }

        var subjectId = ReadRequiredString(node, "subject", "constraints[].subject", diags);
        if (subjectId is null) return Result<ConstraintDef>.Fail(diags);

        var referenceId = ReadRequiredString(node, "reference", "constraints[].reference", diags);
        if (referenceId is null) return Result<ConstraintDef>.Fail(diags);

        if (!knownIds.Contains(subjectId))
        {
            diags.Add(Error(DiagnosticCodes.UnknownIdReference, node.Get("subject")!.Span,
                $"Unknown id '{subjectId}' referenced as subject. Known ids: {string.Join(", ", knownIds.OrderBy(x => x, StringComparer.Ordinal))}."));
        }
        if (!knownIds.Contains(referenceId))
        {
            diags.Add(Error(DiagnosticCodes.UnknownIdReference, node.Get("reference")!.Span,
                $"Unknown id '{referenceId}' referenced as reference. Known ids: {string.Join(", ", knownIds.OrderBy(x => x, StringComparer.Ordinal))}."));
        }
        if (diags.Count > 0) return Result<ConstraintDef>.Fail(diags);

        Direction? direction = null;
        if (node.Get("direction") is JsonString dirText)
        {
            if (!TryParseDirection(dirText.Value, out direction))
            {
                return Result<ConstraintDef>.Fail(Error(DiagnosticCodes.InvalidValue, dirText.Span,
                    $"constraints[].direction '{dirText.Value}' is not a recognized direction (+x, -x, +y, -y, +z, -z)."));
            }
        }

        double gap = 0;
        if (node.Get("gap") is JsonNumber gapNode)
        {
            gap = gapNode.Value;
        }

        Axis? axis = null;
        if (node.Get("axis") is JsonString axisText)
        {
            if (!TryParseAxis(axisText.Value, out axis))
            {
                return Result<ConstraintDef>.Fail(Error(DiagnosticCodes.InvalidValue, axisText.Span,
                    $"constraints[].axis '{axisText.Value}' is not a recognized axis (x, y, z)."));
            }
        }
        if (kind == ConstraintKind.AlignedWith && axis is null)
        {
            return Result<ConstraintDef>.Fail(Error(DiagnosticCodes.MissingRequiredField, node.Span,
                "constraints[].axis is required for an aligned_with constraint."));
        }

        return Result<ConstraintDef>.Ok(new ConstraintDef(kind, subjectId, referenceId, direction, gap, axis, node.Span));
    }

    private static string? ReadRequiredString(JsonObject node, string field, string path, List<Diagnostic> diags)
    {
        if (node.Get(field) is JsonString s) return s.Value;
        diags.Add(Error(DiagnosticCodes.MissingRequiredField, node.Span, $"{path} is missing or is not a string."));
        return null;
    }

    private static int? ReadRequiredInt(JsonObject node, string field, string path, List<Diagnostic> diags)
    {
        if (node.Get(field) is JsonNumber num && num.Value == Math.Floor(num.Value))
        {
            return (int)num.Value;
        }
        diags.Add(Error(DiagnosticCodes.MissingRequiredField, node.Span, $"{path} is missing or is not a whole number."));
        return null;
    }

    private static double? ReadOptionalDouble(JsonObject? node, string field)
        => node?.Get(field) is JsonNumber num ? num.Value : null;

    private static int? ReadOptionalInt(JsonObject? node, string field, string path, List<Diagnostic> diags)
    {
        if (node?.Get(field) is not JsonNumber num) return null;
        if (num.Value == Math.Floor(num.Value)) return (int)num.Value;
        diags.Add(Error(DiagnosticCodes.MissingRequiredField, num.Span, $"{path} is missing or is not a whole number."));
        return null;
    }

    private static bool ReadOptionalBool(JsonObject? node, string field)
        => node?.Get(field) is JsonBool b && b.Value;

    private static bool TryParsePrimitiveKind(string text, out PrimitiveKind kind)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "sphere": kind = PrimitiveKind.Sphere; return true;
            case "box": kind = PrimitiveKind.Box; return true;
            case "cylinder": kind = PrimitiveKind.Cylinder; return true;
            case "cone": kind = PrimitiveKind.Cone; return true;
            case "plane": kind = PrimitiveKind.Plane; return true;
            default: kind = default; return false;
        }
    }

    private static bool TryParseLayoutKind(string text, out LayoutKind kind)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "linear": kind = LayoutKind.Linear; return true;
            case "grid": kind = LayoutKind.Grid; return true;
            case "radial": kind = LayoutKind.Radial; return true;
            case "stacked": kind = LayoutKind.Stacked; return true;
            default: kind = default; return false;
        }
    }

    private static bool TryParseConstraintKind(string text, out ConstraintKind kind)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "on_top_of": kind = ConstraintKind.OnTopOf; return true;
            case "beside": kind = ConstraintKind.Beside; return true;
            case "inside": kind = ConstraintKind.Inside; return true;
            case "at_center_of": kind = ConstraintKind.AtCenterOf; return true;
            case "aligned_with": kind = ConstraintKind.AlignedWith; return true;
            default: kind = default; return false;
        }
    }

    private static bool TryParseDirection(string text, out Direction? direction)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "+x": direction = Direction.PosX; return true;
            case "-x": direction = Direction.NegX; return true;
            case "+y": direction = Direction.PosY; return true;
            case "-y": direction = Direction.NegY; return true;
            case "+z": direction = Direction.PosZ; return true;
            case "-z": direction = Direction.NegZ; return true;
            default: direction = null; return false;
        }
    }

    private static bool TryParseAxis(string text, out Axis? axis)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "x": axis = Axis.X; return true;
            case "y": axis = Axis.Y; return true;
            case "z": axis = Axis.Z; return true;
            default: axis = null; return false;
        }
    }

    private static IReadOnlyList<string> RequiredDimensionKeys(PrimitiveKind kind) => kind switch
    {
        PrimitiveKind.Sphere => new[] { "radius" },
        PrimitiveKind.Box => new[] { "x", "y", "z" },
        PrimitiveKind.Cylinder => new[] { "radius", "height" },
        PrimitiveKind.Cone => new[] { "radius", "height" },
        PrimitiveKind.Plane => new[] { "x", "y" },
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static readonly IReadOnlyDictionary<string, (byte R, byte G, byte B)> NamedColors =
        new Dictionary<string, (byte, byte, byte)>(StringComparer.OrdinalIgnoreCase)
        {
            ["red"] = (220, 40, 40),
            ["green"] = (40, 160, 70),
            ["blue"] = (40, 90, 220),
            ["yellow"] = (230, 200, 40),
            ["orange"] = (230, 130, 30),
            ["purple"] = (140, 60, 180),
            ["gray"] = (128, 128, 128),
            ["grey"] = (128, 128, 128),
            ["black"] = (20, 20, 20),
            ["white"] = (245, 245, 245),
            ["brown"] = (120, 80, 50),
        };

    private static Result<ColorSpec> ParseColor(string text, TextSpan span, string ownerId)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith('#'))
        {
            var hex = trimmed[1..];
            if (hex.Length == 6 &&
                byte.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
                byte.TryParse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
                byte.TryParse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                return Result<ColorSpec>.Ok(new ColorSpec(r, g, b, null));
            }
            return Result<ColorSpec>.Fail(Error(DiagnosticCodes.InvalidValue, span,
                $"objects[id={ownerId}].color '{text}' is not a valid #RRGGBB hex color."));
        }

        if (NamedColors.TryGetValue(trimmed, out var rgb))
        {
            return Result<ColorSpec>.Ok(new ColorSpec(rgb.R, rgb.G, rgb.B, trimmed.ToLowerInvariant()));
        }

        return Result<ColorSpec>.Fail(Error(DiagnosticCodes.InvalidValue, span,
            $"objects[id={ownerId}].color '{text}' is not a recognized color name or #RRGGBB hex value."));
    }

    private static Diagnostic Error(string code, TextSpan? span, string message) =>
        new(code, DiagnosticSeverity.Error, DiagnosticCategory.Semantic, span, message);
}
