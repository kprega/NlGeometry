using NlGeometry.Core.Solving;

namespace NlGeometry.Core.Pipeline;

public sealed record PipelineOutcome(ResolvedScene Scene, string? FixtureId, bool UsedRepair);
