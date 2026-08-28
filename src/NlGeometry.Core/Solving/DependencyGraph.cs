using NlGeometry.Core.Ir;

namespace NlGeometry.Core.Solving;

internal static class DependencyGraph
{
    public static Result<IReadOnlyList<string>> TopologicalOrder(SceneIr scene)
    {
        var duplicateMemberDiagnostics = ValidateNoDuplicateLayoutMembers(scene);
        if (duplicateMemberDiagnostics.Count > 0)
            return Result<IReadOnlyList<string>>.Fail(duplicateMemberDiagnostics);

        var consumedBy = BuildConsumedByMap(scene);
        var unitIds = BuildUnitIds(scene, consumedBy);

        var memberDiagnostics = ValidateNoConsumedMemberReferences(scene, consumedBy);
        if (memberDiagnostics.Count > 0)
            return Result<IReadOnlyList<string>>.Fail(memberDiagnostics);

        var adjacency = BuildAdjacency(scene, unitIds);

        var order = new List<string>();
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in unitIds) state[id] = 0; // 0 = unvisited, 1 = in progress, 2 = done
        var path = new List<string>();

        foreach (var id in unitIds)
        {
            if (state[id] != 0) continue;
            var cycleDiagnostic = Visit(id, adjacency, state, path, order);
            if (cycleDiagnostic != null)
                return Result<IReadOnlyList<string>>.Fail(cycleDiagnostic);
        }

        return Result<IReadOnlyList<string>>.Ok(order);
    }

    private static List<Diagnostic> ValidateNoDuplicateLayoutMembers(SceneIr scene)
    {
        var diagnostics = new List<Diagnostic>();
        var seenByMemberId = new Dictionary<string, LayoutDef>(StringComparer.Ordinal);
        foreach (var layout in scene.Layouts)
        {
            if (seenByMemberId.TryGetValue(layout.MemberId, out var earlier))
            {
                diagnostics.Add(new Diagnostic(DiagnosticCodes.MemberConsumedTwice, DiagnosticSeverity.Error, DiagnosticCategory.Semantic, layout.Span,
                    $"Member '{layout.MemberId}' is consumed by both layout '{earlier.Id}' and layout '{layout.Id}'; a member object can only be consumed by one layout."));
            }
            else
            {
                seenByMemberId[layout.MemberId] = layout;
            }
        }
        return diagnostics;
    }

    private static Dictionary<string, string> BuildConsumedByMap(SceneIr scene)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var layout in scene.Layouts)
        {
            map[layout.MemberId] = layout.Id;
        }
        return map;
    }

    private static List<string> BuildUnitIds(SceneIr scene, Dictionary<string, string> consumedBy)
    {
        var ids = new List<string>();
        foreach (var obj in scene.Objects)
        {
            if (!consumedBy.ContainsKey(obj.Id))
                ids.Add(obj.Id);
        }
        foreach (var layout in scene.Layouts)
        {
            ids.Add(layout.Id);
        }
        return ids;
    }

    private static List<Diagnostic> ValidateNoConsumedMemberReferences(SceneIr scene, Dictionary<string, string> consumedBy)
    {
        var diagnostics = new List<Diagnostic>();
        foreach (var c in scene.Constraints)
        {
            if (consumedBy.TryGetValue(c.SubjectId, out var subjectLayoutId))
            {
                diagnostics.Add(new Diagnostic(DiagnosticCodes.ConstraintOnConsumedMember, DiagnosticSeverity.Error, DiagnosticCategory.Semantic, c.Span,
                    $"'{c.SubjectId}' is a member template consumed by layout '{subjectLayoutId}' and cannot be constrained directly; constrain layout '{subjectLayoutId}' instead."));
            }
            if (consumedBy.TryGetValue(c.ReferenceId, out var referenceLayoutId))
            {
                diagnostics.Add(new Diagnostic(DiagnosticCodes.ConstraintOnConsumedMember, DiagnosticSeverity.Error, DiagnosticCategory.Semantic, c.Span,
                    $"'{c.ReferenceId}' is a member template consumed by layout '{referenceLayoutId}' and cannot be referenced directly; reference layout '{referenceLayoutId}' instead."));
            }
        }
        return diagnostics;
    }

    private static Dictionary<string, List<(string ReferenceId, TextSpan Span)>> BuildAdjacency(SceneIr scene, List<string> unitIds)
    {
        var adjacency = new Dictionary<string, List<(string ReferenceId, TextSpan Span)>>(StringComparer.Ordinal);
        foreach (var id in unitIds) adjacency[id] = new List<(string ReferenceId, TextSpan Span)>();
        foreach (var c in scene.Constraints)
        {
            if (!adjacency[c.SubjectId].Any(e => e.ReferenceId == c.ReferenceId))
                adjacency[c.SubjectId].Add((c.ReferenceId, c.Span));
        }
        return adjacency;
    }

    private static Diagnostic? Visit(
        string id,
        Dictionary<string, List<(string ReferenceId, TextSpan Span)>> adjacency,
        Dictionary<string, int> state,
        List<string> path,
        List<string> order)
    {
        state[id] = 1;
        path.Add(id);
        foreach (var (depId, edgeSpan) in adjacency[id])
        {
            if (state[depId] == 1)
            {
                var cycleStart = path.IndexOf(depId);
                var cycle = path.Skip(cycleStart).Append(depId);
                return new Diagnostic(DiagnosticCodes.ConstraintCycle, DiagnosticSeverity.Error, DiagnosticCategory.Semantic, edgeSpan,
                    $"Cyclic constraint dependency: {string.Join(" -> ", cycle)}");
            }
            if (state[depId] == 0)
            {
                var cycleDiagnostic = Visit(depId, adjacency, state, path, order);
                if (cycleDiagnostic != null) return cycleDiagnostic;
            }
        }
        path.RemoveAt(path.Count - 1);
        state[id] = 2;
        order.Add(id);
        return null;
    }
}
