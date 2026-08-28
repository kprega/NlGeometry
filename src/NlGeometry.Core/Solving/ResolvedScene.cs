namespace NlGeometry.Core.Solving;

using NlGeometry.Core.Ir;
using NlGeometry.Core.MathTypes;
using System.Collections.Generic;

public sealed record PlacedPrimitive(
    string Name,
    PrimitiveKind Kind,
    IReadOnlyDictionary<string, double> Dimensions,
    Frame Frame,
    ColorSpec? Color,
    string GroupId,
    string Role);

public sealed record SceneGroup(string Id, string Role, IReadOnlyList<string> MemberNames);

public sealed record ResolvedScene(IReadOnlyList<PlacedPrimitive> Primitives, IReadOnlyList<SceneGroup> Groups);
