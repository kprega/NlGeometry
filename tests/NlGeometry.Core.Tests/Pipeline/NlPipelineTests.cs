using NlGeometry.Core.Llm;
using NlGeometry.Core.Pipeline;
using Xunit;

namespace NlGeometry.Core.Tests.Pipeline;

public class NlPipelineTests
{
    private const string ValidSphereScene =
        "{\"objects\":[{\"id\":\"s\",\"type\":\"sphere\",\"dimensions\":{\"radius\":1}}],\"layouts\":[],\"constraints\":[]}";

    private const string DuplicateKeySphereScene =
        "{\"objects\":[{\"id\":\"s\",\"type\":\"sphere\",\"dimensions\":{\"radius\":2,\"radius\":3}}],\"layouts\":[],\"constraints\":[]}";

    private sealed class StubLlmClient : ILlmClient
    {
        private readonly Queue<LlmResponse> _responses;
        public List<LlmRequest> Requests { get; } = new();

        public StubLlmClient(params LlmResponse[] responses)
        {
            _responses = new Queue<LlmResponse>(responses);
        }

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }
    }

    [Fact]
    public async Task CleanResponseResolvesWithoutRetry()
    {
        var client = new StubLlmClient(new LlmResponse(ValidSphereScene, "sphere_fixture"));
        var pipeline = new NlPipeline(client);

        var result = await pipeline.RunAsync("place a sphere");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.UsedRepair);
        Assert.Equal("sphere_fixture", result.Value.FixtureId);
        Assert.Single(client.Requests);
        Assert.Single(result.Value.Scene.Primitives);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task SemanticFailureRejectsImmediatelyWithoutRetry()
    {
        var unsupportedText = "{\"unsupported_request\":\"a chair is not a supported primitive geometry\"}";
        var client = new StubLlmClient(new LlmResponse(unsupportedText, "chair_fixture"));
        var pipeline = new NlPipeline(client);

        var result = await pipeline.RunAsync("draw me a chair");

        Assert.False(result.IsSuccess);
        Assert.Single(client.Requests);
        Assert.Contains(result.Diagnostics, d => d.Code == "NLG207");
    }

    [Fact]
    public async Task SyntacticFailureRetriesOnceAndSucceeds()
    {
        var brokenText = "not json at all, no braces";
        var client = new StubLlmClient(
            new LlmResponse(brokenText, "broken_fixture"),
            new LlmResponse(ValidSphereScene, "broken_fixture_fixed"));
        var pipeline = new NlPipeline(client);

        var result = await pipeline.RunAsync("place a sphere please");

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.UsedRepair);
        Assert.Equal("broken_fixture_fixed", result.Value.FixtureId);
        Assert.Equal(2, client.Requests.Count);
        Assert.Equal(brokenText, client.Requests[1].PreviousResponse);
        Assert.NotNull(client.Requests[1].Diagnostics);
        Assert.NotEmpty(client.Requests[1].Diagnostics!);
    }

    [Fact]
    public async Task SyntacticFailureOnRetryReturnsDiagnosticsFromBothAttempts()
    {
        var firstBrokenText = "not json at all, no braces";
        var secondBrokenText = "{ unterminated";
        var client = new StubLlmClient(
            new LlmResponse(firstBrokenText, "broken_fixture"),
            new LlmResponse(secondBrokenText, "broken_fixture"));
        var pipeline = new NlPipeline(client);

        var expectedFirstCount = NlGeometry.Core.Parsing.JsonParser.Parse(firstBrokenText).Diagnostics.Count;
        var expectedSecondCount = NlGeometry.Core.Parsing.JsonParser.Parse(secondBrokenText).Diagnostics.Count;

        var result = await pipeline.RunAsync("place a sphere please");

        Assert.False(result.IsSuccess);
        Assert.Equal(2, client.Requests.Count);
        Assert.Equal(expectedFirstCount + expectedSecondCount, result.Diagnostics.Count);
    }

    [Fact]
    public async Task SuccessfulParseWarningsArePassedThroughToOutcome()
    {
        var client = new StubLlmClient(new LlmResponse(DuplicateKeySphereScene, "sphere_fixture"));
        var pipeline = new NlPipeline(client);

        var result = await pipeline.RunAsync("place a sphere with a duplicate radius");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.UsedRepair);
        Assert.Contains(result.Diagnostics, d => d.Code == "NLG104");
    }

    [Fact]
    public async Task RepairedParseWarningsArePassedThroughToOutcome()
    {
        var brokenText = "not json at all, no braces";
        var client = new StubLlmClient(
            new LlmResponse(brokenText, "broken_fixture"),
            new LlmResponse(DuplicateKeySphereScene, "broken_fixture_fixed"));
        var pipeline = new NlPipeline(client);

        var result = await pipeline.RunAsync("place a sphere please");

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.UsedRepair);
        Assert.Contains(result.Diagnostics, d => d.Code == "NLG104");
    }

    // A response with FixtureId == null is FixtureLlmClient's mocked-path "no match" signal:
    // the Text is the example-prompts listing, not scene JSON. It must never be parsed or retried.
    [Fact]
    public async Task UnmatchedResponse_ReturnsFailureWithoutParsingOrRetrying()
    {
        var examplePromptsListing = "No fixture matched this prompt. Try one of these example prompts:\n- foo\n- bar";
        var client = new StubLlmClient(new LlmResponse(examplePromptsListing, null));
        var pipeline = new NlPipeline(client);

        var result = await pipeline.RunAsync("something nobody wrote a fixture for");

        Assert.False(result.IsSuccess);
        Assert.Single(client.Requests);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal(examplePromptsListing, diag.Message);
    }

    private sealed class CountingLlmClient : ILlmClient
    {
        private readonly ILlmClient _inner;
        public int CallCount { get; private set; }

        public CountingLlmClient(ILlmClient inner) => _inner = inner;

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default)
        {
            CallCount++;
            return _inner.CompleteAsync(request, ct);
        }
    }

    private static string CreateTempFixturesDirWithTwoFixtures()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nlg-pipeline-fixtures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "sphere_origin.json"), """
        {
          "id": "sphere_origin",
          "keywords": ["sphere", "origin"],
          "example_prompt": "Place a sphere at the origin",
          "repair_fixture": null,
          "response": "{\"objects\":[{\"id\":\"s\",\"type\":\"sphere\",\"dimensions\":{\"radius\":1}}]}"
        }
        """);
        File.WriteAllText(Path.Combine(dir, "box_grid.json"), """
        {
          "id": "box_grid",
          "keywords": ["grid", "box"],
          "example_prompt": "Make a grid of boxes",
          "repair_fixture": null,
          "response": "{\"objects\":[{\"id\":\"b\",\"type\":\"box\",\"dimensions\":{\"x\":1,\"y\":1,\"z\":1}}]}"
        }
        """);
        return dir;
    }

    [Fact]
    public async Task RealFixtureClient_UnmatchedPrompt_FailsWithExamplePromptsAndExactlyOneCall()
    {
        var dir = CreateTempFixturesDirWithTwoFixtures();
        var counting = new CountingLlmClient(new FixtureLlmClient(dir));
        var pipeline = new NlPipeline(counting);

        var result = await pipeline.RunAsync("purple elephant dancing quietly under a green moon");

        Assert.False(result.IsSuccess);
        Assert.Equal(1, counting.CallCount);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Contains("Place a sphere at the origin", diag.Message);
        Assert.Contains("Make a grid of boxes", diag.Message);
    }

    [Fact]
    public async Task RealFixtureClient_UnmatchedPromptAfterSuccessfulRun_FailsCleanlyWithoutReplayingPreviousScene()
    {
        var dir = CreateTempFixturesDirWithTwoFixtures();
        var client = new FixtureLlmClient(dir);
        var pipeline = new NlPipeline(client);

        var firstResult = await pipeline.RunAsync("Place a sphere at the origin");
        Assert.True(firstResult.IsSuccess);
        Assert.Single(firstResult.Value.Scene.Primitives);

        var secondResult = await pipeline.RunAsync("purple elephant dancing quietly under a green moon");

        Assert.False(secondResult.IsSuccess);
        var diag = Assert.Single(secondResult.Diagnostics);
        Assert.Contains("Place a sphere at the origin", diag.Message);
        Assert.Contains("Make a grid of boxes", diag.Message);
    }
}
