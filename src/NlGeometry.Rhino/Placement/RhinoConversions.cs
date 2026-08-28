using NlGeometry.Core.MathTypes;

namespace NlGeometry.Rhino.Placement;

// NB: this project's own namespace is "NlGeometry.Rhino", which shadows the global "Rhino"
// namespace (RhinoCommon) for unqualified/qualified-name lookups performed from within it or any
// nested namespace (C# searches enclosing namespaces before the global namespace). Plain
// "Rhino.Geometry.X" here would resolve "Rhino" to this project's own namespace and fail to find
// a nested "Geometry" member (CS0234), so RhinoCommon types are reached via "global::Rhino...".
internal static class RhinoConversions
{
    public static global::Rhino.Geometry.Point3d ToRhinoPoint(this Vec3 v) => new(v.X, v.Y, v.Z);

    public static global::Rhino.Geometry.Vector3d ToRhinoVector(this Vec3 v) => new(v.X, v.Y, v.Z);

    public static global::Rhino.Geometry.Plane ToRhinoPlane(this Frame frame) =>
        new(frame.Origin.ToRhinoPoint(), frame.XAxis.ToRhinoVector(), frame.YAxis.ToRhinoVector());
}
