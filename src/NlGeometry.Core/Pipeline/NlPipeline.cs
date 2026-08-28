using NlGeometry.Core.Llm;
using NlGeometry.Core.Parsing;
using NlGeometry.Core.Semantics;
using NlGeometry.Core.Solving;

namespace NlGeometry.Core.Pipeline;

public sealed class NlPipeline
{
    private readonly ILlmClient _client;

    public NlPipeline(ILlmClient client)
    {
        _client = client;
    }

    public async Task<Result<PipelineOutcome>> RunAsync(string prompt, CancellationToken ct = default)
    {
        var response = await _client.CompleteAsync(new LlmRequest(prompt, null, null), ct);

        // FixtureId == null on the very first response is FixtureLlmClient's mocked-path signal
        // that no fixture matched the prompt (response.Text is the example-prompts listing, not
        // scene JSON). It must not be parsed or retried: parsing it produces a confusing NLG105,
        // and retrying either throws (no fixture was ever served) or -- on a client that already
        // served a fixture earlier -- silently replays that previous fixture's repair pair. If a
        // future live-tier ILlmClient ever legitimately returns FixtureId == null for a real
        // response, this gate would incorrectly block it; see DESIGN.md's repair-routing section.
        if (response.FixtureId is null)
        {
            return Result<PipelineOutcome>.Fail(new Diagnostic(
                DiagnosticCodes.NoFixtureMatched, DiagnosticSeverity.Error, DiagnosticCategory.Syntactic, null,
                response.Text));
        }

        var parseResult = JsonParser.Parse(response.Text);
        var usedRepair = false;
        var fixtureId = response.FixtureId;

        if (!parseResult.IsSuccess)
        {
            var firstDiagnostics = parseResult.Diagnostics;

            var retryResponse = await _client.CompleteAsync(
                new LlmRequest(prompt, response.Text, firstDiagnostics), ct);

            var retryParseResult = JsonParser.Parse(retryResponse.Text);
            if (!retryParseResult.IsSuccess)
            {
                var combined = new List<Diagnostic>(firstDiagnostics);
                combined.AddRange(retryParseResult.Diagnostics);
                return Result<PipelineOutcome>.Fail(combined);
            }

            parseResult = retryParseResult;
            usedRepair = true;
            fixtureId = retryResponse.FixtureId;
        }

        var semanticResult = SemanticAnalyzer.Analyze(parseResult.Value);
        if (!semanticResult.IsSuccess)
        {
            return Result<PipelineOutcome>.Fail(semanticResult.Diagnostics);
        }

        var solveResult = ConstraintSolver.Solve(semanticResult.Value);
        if (!solveResult.IsSuccess)
        {
            return Result<PipelineOutcome>.Fail(solveResult.Diagnostics);
        }

        var warnings = new List<Diagnostic>(parseResult.Diagnostics);
        warnings.AddRange(semanticResult.Diagnostics);
        warnings.AddRange(solveResult.Diagnostics);

        var outcome = new PipelineOutcome(solveResult.Value, fixtureId, usedRepair);
        return Result<PipelineOutcome>.Ok(outcome, warnings);
    }
}
