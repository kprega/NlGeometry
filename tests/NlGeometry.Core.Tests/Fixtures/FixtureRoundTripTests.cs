using NlGeometry.Core.Llm;
using NlGeometry.Core.Pipeline;
using System.Text.Json;
using Xunit;

namespace NlGeometry.Core.Tests.Fixtures;

public class FixtureRoundTripTests
{
    private static readonly string FixturesDir = Path.Combine(AppContext.BaseDirectory, "fixtures");

    private static readonly Dictionary<string, string> WellKnownRejections = new()
    {
        ["unresolvable_ref_missing_base"] = "NLG205",
        ["contradictory_constraints_sphere"] = "NLG303",
        ["unsupported_operation_chair"] = "NLG207",
    };

    private static readonly Dictionary<string, string> WellKnownRepairs = new()
    {
        ["malformed_unterminated_string"] = "sphere_repair_ok",
    };

    public static IEnumerable<object[]> AllFixtureIds()
    {
        if (!Directory.Exists(FixturesDir))
        {
            yield break;
        }

        foreach (var path in Directory.EnumerateFiles(FixturesDir, "*.json").OrderBy(p => p))
        {
            using var stream = File.OpenRead(path);
            using var doc = JsonDocument.Parse(stream);
            yield return new object[] { doc.RootElement.GetProperty("id").GetString()! };
        }
    }

    [Fact]
    public void FixturesDirectory_HasAtLeast25Fixtures()
    {
        var count = Directory.Exists(FixturesDir)
            ? Directory.EnumerateFiles(FixturesDir, "*.json").Count()
            : 0;

        Assert.True(count >= 25, $"Expected at least 25 fixtures, found {count} in {FixturesDir}");
    }

    [Theory]
    [MemberData(nameof(AllFixtureIds))]
    public async Task Fixture_RoundTrips_As_Designated(string fixtureId)
    {
        var path = Path.Combine(FixturesDir, fixtureId + ".json");
        using var stream = File.OpenRead(path);
        using var doc = JsonDocument.Parse(stream);
        var prompt = doc.RootElement.GetProperty("example_prompt").GetString()!;

        var client = new FixtureLlmClient(FixturesDir);
        var pipeline = new NlPipeline(client);
        var result = await pipeline.RunAsync(prompt);

        if (WellKnownRejections.TryGetValue(fixtureId, out var expectedCode))
        {
            Assert.False(result.IsSuccess, $"Expected fixture '{fixtureId}' to be rejected");
            Assert.Contains(result.Diagnostics, d => d.Code == expectedCode);
        }
        else if (WellKnownRepairs.TryGetValue(fixtureId, out var expectedFinalId))
        {
            Assert.True(result.IsSuccess, $"Expected fixture '{fixtureId}' to resolve after repair");
            Assert.True(result.Value.UsedRepair);
            Assert.Equal(expectedFinalId, result.Value.FixtureId);
        }
        else
        {
            Assert.True(result.IsSuccess, $"Expected fixture '{fixtureId}' to resolve directly");
            Assert.False(result.Value.UsedRepair);
            Assert.Equal(fixtureId, result.Value.FixtureId);
        }
    }

    [Fact]
    public async Task RadialOrientedSigns_FirstMemberHonorsStartAngleDegAndIsNotAtAngleZero()
    {
        var client = new FixtureLlmClient(FixturesDir);
        var pipeline = new NlPipeline(client);

        // This is the fixture's own example_prompt: "Arrange 4 boxes in a circle of radius 5,
        // each rotated to face outward, starting at 45 degrees." Its response sets
        // start_angle_deg: 45, radius: 5. If the analyzer drops start_angle_deg (reads the
        // wrong JSON key), the first member silently lands back at angle 0 instead of 45.
        var result = await pipeline.RunAsync(
            "Arrange 4 boxes in a circle of radius 5, each rotated to face outward, starting at 45 degrees.");

        Assert.True(result.IsSuccess);
        Assert.Equal("radial_oriented_signs", result.Value.FixtureId);

        var firstMember = result.Value.Scene.Primitives[0];
        double theta0 = 45.0 * Math.PI / 180.0;
        Assert.Equal(5.0 * Math.Cos(theta0), firstMember.Frame.Origin.X, precision: 6);
        Assert.Equal(5.0 * Math.Sin(theta0), firstMember.Frame.Origin.Y, precision: 6);

        // Sanity: this is explicitly NOT the angle-0 position a dropped start_angle_deg would produce.
        Assert.NotEqual(5.0, firstMember.Frame.Origin.X, precision: 3);
    }
}
