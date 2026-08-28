using NlGeometry.Core.Llm;
using NlGeometry.Core.Pipeline;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace NlGeometry.Core.Tests.Fixtures;

/// <summary>
/// Hardens fixture keyword data against the class of weakness where a bare function/stop word
/// (e.g. "put") is itself a df=1 keyword on some fixture, so a one-word prompt with no actual
/// content clears the 0.5 resolution threshold and silently builds a full scene. This does not
/// touch the scoring algorithm (rarity-weighted 1/df, threshold 0.5, contiguous-phrase matching) —
/// only the keyword data fixtures ship. A content-word solo match (e.g. typing "zephyr") remains
/// acceptable mock behavior; see DESIGN.md's "Fixture coverage and resolution" section.
/// </summary>
public class FixtureResolutionHardeningTests
{
    private static readonly string FixturesDir = Path.Combine(AppContext.BaseDirectory, "fixtures");

    // Two classes of banned single-token keyword: verbs-of-asking/prepositions/articles (the
    // original embedded list), and the generic magnitude/orientation/quality adjectives found by
    // the round-2 re-sweep (align, top, row, line are prepositional/verb leftovers from round 1's
    // fixes; flat, small, large, wide, tall, big, long, horizontal, vertical, colored are bare
    // adjectives that -- like "put" -- carry no identifying content about which primitive, color,
    // or layout is wanted). This list is intentionally NOT exhaustive: a future generic word
    // outside it still needs a human author's judgment call, the same audit-style reasoning that
    // found these two rounds' entries -- see README's "Adding a fixture" section.
    private static readonly string[] StopWordList =
    {
        "put", "make", "create", "place", "arrange", "build",
        "a", "an", "the", "of", "with", "on", "in", "at", "to", "and",
        "align", "top", "flat", "small", "large", "wide", "tall", "row", "line", "big", "long",
        "horizontal", "vertical", "colored"
    };

    // Prompts a real user might type that carry no distinguishing content word. None of these
    // should ever clear the resolution threshold -- every one of them must produce the
    // example-prompts listing miss (NLG106), never a built scene.
    public static IEnumerable<object[]> FunctionWordPrompts()
    {
        yield return new object[] { "put" };
        yield return new object[] { "make" };
        yield return new object[] { "create" };
        yield return new object[] { "a" };
        yield return new object[] { "the" };
        yield return new object[] { "of" };
        yield return new object[] { "with" };
        yield return new object[] { "place" };
        yield return new object[] { "arrange" };
        yield return new object[] { "build" };
        yield return new object[] { "on top" };
    }

    [Theory]
    [MemberData(nameof(FunctionWordPrompts))]
    public async Task FunctionWordPrompt_MissesResolution_InsteadOfBuildingAScene(string prompt)
    {
        var client = new FixtureLlmClient(FixturesDir);
        var pipeline = new NlPipeline(client);

        var result = await pipeline.RunAsync(prompt);

        Assert.False(result.IsSuccess,
            $"Prompt '{prompt}' unexpectedly resolved to a fixture and built a scene; " +
            "a bare function/stop word must miss and list the example prompts instead.");
        Assert.Contains(result.Diagnostics, d => d.Code == "NLG106");
    }

    private sealed record FixtureFile(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("keywords")] List<string> Keywords);

    private static IEnumerable<FixtureFile> LoadAllFixtures()
    {
        Assert.True(Directory.Exists(FixturesDir), $"Fixtures directory not found at {FixturesDir}.");
        foreach (var file in Directory.EnumerateFiles(FixturesDir, "*.json"))
        {
            var fixture = JsonSerializer.Deserialize<FixtureFile>(File.ReadAllText(file));
            Assert.NotNull(fixture);
            yield return fixture!;
        }
    }

    // Keeps future fixture authors honest: a single-token keyword must never be a bare
    // function/stop word. A multi-word phrase that merely contains one (e.g. "spheres inside",
    // "on top" as part of a longer phrase) is fine -- only the standalone single-token case is
    // the summon-a-scene-from-nothing hazard this class of test exists to prevent.
    [Fact]
    public void No_fixture_uses_a_bare_stop_word_as_a_standalone_keyword()
    {
        var violations = new List<string>();
        foreach (var fixture in LoadAllFixtures())
        {
            foreach (var keyword in fixture.Keywords)
            {
                var normalized = keyword.Trim().ToLowerInvariant();
                var isSingleToken = !normalized.Contains(' ');
                if (isSingleToken && StopWordList.Contains(normalized))
                {
                    violations.Add($"{fixture.Id}: '{keyword}'");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "Fixture(s) use a bare stop word as a standalone keyword: " + string.Join(", ", violations));
    }
}
