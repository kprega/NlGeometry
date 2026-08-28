using NlGeometry.Core.Ir;
using NlGeometry.Core.Solving;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using System.Drawing;

namespace NlGeometry.Rhino.Placement;

// NB: the brief assumed a `LayerTable.FindName(string, Guid)` overload; the installed RhinoCommon
// 8.34 package only exposes `FindName(string)` and `FindName(string, int startIndex)`. The one call
// site below that still uses `FindName` looks up the single, literal, globally-unique top-level
// layer name "NLGeometry" (found-or-created once and reused across every run of the command), so
// the single-argument overload is behaviorally equivalent there. Every other layer lookup (the
// per-run child layer under "NLGeometry", and role sublayers under that) is resolved by walking
// `doc.Layers` and comparing `ParentLayerId` directly, never by name lookup, since sibling layers
// under different parents are legitimately allowed to share a name and `FindName` has no
// parent-scoped overload to disambiguate them.
public static class GeometryBuilder
{
    private const string ParentLayerName = "NLGeometry";

    public static void Build(RhinoDoc doc, ResolvedScene scene, string promptSlug)
    {
        uint undoSerial = doc.BeginUndoRecord($"NLGeometry: {promptSlug}");
        try
        {
            Layer parentLayer = FindOrCreateParentLayer(doc);
            (Layer runLayer, string runLayerName) = CreateRunLayer(doc, parentLayer, promptSlug);

            Dictionary<string, int> sublayerIndexByRole = CreateRoleSublayers(doc, scene, runLayer);

            var idByName = new Dictionary<string, Guid>();
            foreach (PlacedPrimitive primitive in scene.Primitives)
            {
                ObjectAttributes attributes = new()
                {
                    Name = primitive.Name,
                    LayerIndex = sublayerIndexByRole[primitive.Role]
                };
                if (primitive.Color is { } color)
                {
                    attributes.ColorSource = ObjectColorSource.ColorFromObject;
                    attributes.ObjectColor = Color.FromArgb(color.R, color.G, color.B);
                }

                idByName[primitive.Name] = AddPrimitive(doc, primitive, attributes);
            }

            foreach (SceneGroup group in scene.Groups)
            {
                List<Guid> memberIds = group.MemberNames
                    .Where(idByName.ContainsKey)
                    .Select(name => idByName[name])
                    .ToList();
                if (memberIds.Count == 0)
                {
                    continue;
                }

                doc.Groups.Add(memberIds);
            }

            RhinoApp.WriteLine($"Created {scene.Primitives.Count} objects on layer {ParentLayerName}::{runLayerName}");
        }
        finally
        {
            doc.EndUndoRecord(undoSerial);
        }

        doc.Views.Redraw();
    }

    // Found-or-created once, then reused across every run of the command: every scene this plugin
    // ever creates lives under this single, literal top-level layer, never a per-run one. `::` is
    // Rhino's own reserved layer-path separator, so a *literal* layer name may never contain it --
    // this is exactly the bug this method exists to avoid: an earlier version passed
    // "NLGeometry::<slug>" as one literal top-level name, which Rhino would silently misinterpret
    // as a path rather than a name.
    private static Layer FindOrCreateParentLayer(RhinoDoc doc)
    {
        Layer? existing = doc.Layers.FindName(ParentLayerName);
        if (existing is not null)
        {
            return existing;
        }

        Layer parent = new() { Name = ParentLayerName };
        int index = doc.Layers.Add(parent);
        return doc.Layers[index];
    }

    // One child layer per run, named after the prompt's slug, collision-numbered (-2, -3, ...)
    // among "NLGeometry"'s existing children only -- a slug colliding with a child of some other
    // top-level layer is irrelevant, since Rhino layer names only need to be unique among siblings.
    private static (Layer Layer, string Name) CreateRunLayer(RhinoDoc doc, Layer parentLayer, string promptSlug)
    {
        string candidate = promptSlug;
        int suffix = 2;
        while (FindChildLayer(doc, parentLayer.Id, candidate) is not null)
        {
            candidate = $"{promptSlug}-{suffix}";
            suffix++;
        }

        Layer runLayer = new() { Name = candidate, ParentLayerId = parentLayer.Id };
        int index = doc.Layers.Add(runLayer);
        return (doc.Layers[index], candidate);
    }

    private static Layer? FindChildLayer(RhinoDoc doc, Guid parentId, string name)
    {
        foreach (Layer layer in doc.Layers)
        {
            if (layer.ParentLayerId == parentId && layer.Name == name)
            {
                return layer;
            }
        }
        return null;
    }

    private static Dictionary<string, int> CreateRoleSublayers(RhinoDoc doc, ResolvedScene scene, Layer runLayer)
    {
        var roleOrder = new List<string>();
        var rolesSeen = new HashSet<string>();
        foreach (PlacedPrimitive primitive in scene.Primitives)
        {
            if (rolesSeen.Add(primitive.Role))
            {
                roleOrder.Add(primitive.Role);
            }
        }

        var sublayerIndexByRole = new Dictionary<string, int>();
        foreach (string role in roleOrder)
        {
            Layer sublayer = new() { Name = role, ParentLayerId = runLayer.Id };
            sublayerIndexByRole[role] = doc.Layers.Add(sublayer);
        }

        return sublayerIndexByRole;
    }

    private static Guid AddPrimitive(RhinoDoc doc, PlacedPrimitive primitive, ObjectAttributes attributes)
    {
        Plane plane = primitive.Frame.ToRhinoPlane();
        IReadOnlyDictionary<string, double> dims = primitive.Dimensions;

        switch (primitive.Kind)
        {
            case PrimitiveKind.Sphere:
                {
                    double radius = dims["radius"];
                    Sphere sphere = new(plane.Origin + plane.ZAxis * radius, radius);
                    return doc.Objects.AddSphere(sphere, attributes);
                }
            case PrimitiveKind.Box:
                {
                    double x = dims["x"];
                    double y = dims["y"];
                    double z = dims["z"];
                    Box box = new(plane,
                        new Interval(-x / 2.0, x / 2.0),
                        new Interval(-y / 2.0, y / 2.0),
                        new Interval(0.0, z));
                    return doc.Objects.AddBox(box, attributes);
                }
            case PrimitiveKind.Cylinder:
                {
                    double radius = dims["radius"];
                    double height = dims["height"];
                    Circle circle = new(plane, radius);
                    Cylinder cylinder = new(circle, height);
                    Brep brep = cylinder.ToBrep(true, true);
                    return doc.Objects.AddBrep(brep, attributes);
                }
            case PrimitiveKind.Cone:
                {
                    // Confirmed live in Rhino 8: `Cone(Plane, height, radius)` puts the APEX at
                    // `plane.Origin` and grows the BASE circle to `plane.Origin + height * plane.ZAxis`
                    // -- apex-at-plane-origin, base-along-positive-Z. That is the reverse of every
                    // other primitive here, which all use the base-center `Frame` convention (shape
                    // sits ON the frame plane at z=0, grows along +Z). Passing `plane` unmodified put
                    // the apex on the ground (z=0) and the base circle floating at z=height -- an
                    // inverted cone, exactly as observed live.
                    //
                    // Fix: build the cone from a plane at the TOP point
                    // `frame.Origin + frame.ZAxis * height`, X axis kept, Y axis negated (so its Z axis
                    // is `-frame.ZAxis`). Cone's apex then lands at that top point (z=height, pointing
                    // up); its base -- apex plane's origin plus `height * apexPlane.ZAxis`, i.e.
                    // `(frame.Origin + frame.ZAxis*height) + height*(-frame.ZAxis) = frame.Origin` --
                    // lands back on the frame plane (z=0). Base on the ground, apex up, matching every
                    // other primitive's base-center convention. `height` is passed positive, as
                    // RhinoCommon's own doc requires ("height of cone along positive plane Z axis").
                    double radius = dims["radius"];
                    double height = dims["height"];
                    Point3d apexOrigin = plane.Origin + plane.ZAxis * height;
                    Plane apexPlane = new(apexOrigin, plane.XAxis, -plane.YAxis);
                    Cone cone = new(apexPlane, height, radius);
                    Brep brep = cone.ToBrep(true);
                    return doc.Objects.AddBrep(brep, attributes);
                }
            case PrimitiveKind.Plane:
                {
                    double x = dims["x"];
                    double y = dims["y"];
                    PlaneSurface surface = new(plane,
                        new Interval(-x / 2.0, x / 2.0),
                        new Interval(-y / 2.0, y / 2.0));
                    return doc.Objects.AddSurface(surface, attributes);
                }
            default:
                throw new InvalidOperationException($"Unhandled primitive kind: {primitive.Kind}");
        }
    }
}
