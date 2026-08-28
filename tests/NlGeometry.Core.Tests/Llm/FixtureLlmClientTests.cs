using NlGeometry.Core.Llm;
using Xunit;

namespace NlGeometry.Core.Tests.Llm;

public class FixtureLlmClientTests
{
    private static string CreateTempFixturesDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nlg-fixtures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void WriteFixture(string dir, string fileName, string json)
    {
        File.WriteAllText(Path.Combine(dir, fileName), json);
    }

    [Fact]
    public async Task ResolvesSingleFixtureByKeywordMatch()
    {
        var dir = CreateTempFixturesDir();
        WriteFixture(dir, "sphere_origin.json", @"
        {
          ""id"": ""sphere_origin"",
          ""keywords"": [""sphere"", ""origin""],
          ""example_prompt"": ""Place a sphere at the origin"",
          ""repair_fixture"": null,
          ""response"": ""{\""objects\"":[{\""id\"":\""s\"",\""type\"":\""sphere\"",\""dimensions\"":{\""radius\"":1}}]}""
        }");

        var client = new FixtureLlmClient(dir);
        var response = await client.CompleteAsync(new LlmRequest("Place a sphere at the origin please", null, null));

        Assert.Equal("sphere_origin", response.FixtureId);
        Assert.Contains("\"type\":\"sphere\"", response.Text);
    }

    [Fact]
    public async Task RarityWeightedScoringPrefersRareKeywordMatchOverCommonKeywordCluster()
    {
        var dir = CreateTempFixturesDir();
        WriteFixture(dir, "x_common.json", @"{ ""id"": ""x_common"", ""keywords"": [""make"", ""object"", ""thing""], ""example_prompt"": ""Make a generic object thing"", ""repair_fixture"": null, ""response"": ""X-RESPONSE"" }");
        WriteFixture(dir, "filler_one.json", @"{ ""id"": ""filler_one"", ""keywords"": [""make"", ""object"", ""thing""], ""example_prompt"": ""filler one"", ""repair_fixture"": null, ""response"": ""P1"" }");
        WriteFixture(dir, "filler_two.json", @"{ ""id"": ""filler_two"", ""keywords"": [""make"", ""object"", ""thing""], ""example_prompt"": ""filler two"", ""repair_fixture"": null, ""response"": ""P2"" }");
        WriteFixture(dir, "filler_three.json", @"{ ""id"": ""filler_three"", ""keywords"": [""make"", ""object"", ""thing""], ""example_prompt"": ""filler three"", ""repair_fixture"": null, ""response"": ""P3"" }");
        WriteFixture(dir, "y_rare.json", @"{ ""id"": ""y_rare"", ""keywords"": [""zephyr""], ""example_prompt"": ""Summon a zephyr"", ""repair_fixture"": null, ""response"": ""Y-RESPONSE"" }");

        var client = new FixtureLlmClient(dir);
        var response = await client.CompleteAsync(new LlmRequest("make an object thing with zephyr energy", null, null));

        Assert.Equal("y_rare", response.FixtureId);
        Assert.Equal("Y-RESPONSE", response.Text);
    }

    [Fact]
    public async Task ReturnsMissMessageListingExamplePromptsWhenNoFixtureClearsThreshold()
    {
        var dir = CreateTempFixturesDir();
        WriteFixture(dir, "sphere_origin.json", @"{ ""id"": ""sphere_origin"", ""keywords"": [""sphere"", ""origin""], ""example_prompt"": ""Place a sphere at the origin"", ""repair_fixture"": null, ""response"": ""SPHERE-RESPONSE"" }");
        WriteFixture(dir, "box_grid.json", @"{ ""id"": ""box_grid"", ""keywords"": [""grid"", ""box""], ""example_prompt"": ""Make a grid of boxes"", ""repair_fixture"": null, ""response"": ""GRID-RESPONSE"" }");

        var client = new FixtureLlmClient(dir);
        var response = await client.CompleteAsync(new LlmRequest("purple elephant dancing quietly", null, null));

        Assert.Null(response.FixtureId);
        Assert.Contains("Place a sphere at the origin", response.Text);
        Assert.Contains("Make a grid of boxes", response.Text);
    }

    [Fact]
    public async Task RepairCallReturnsNamedRepairFixtureResponse()
    {
        var dir = CreateTempFixturesDir();
        WriteFixture(dir, "broken_json.json", @"{ ""id"": ""broken_json"", ""keywords"": [""broken""], ""example_prompt"": ""trigger broken json"", ""repair_fixture"": ""broken_json_fixed"", ""response"": ""{ objects: [ }"" }");
        WriteFixture(dir, "broken_json_fixed.json", @"{ ""id"": ""broken_json_fixed"", ""keywords"": [], ""example_prompt"": ""trigger broken json"", ""repair_fixture"": null, ""response"": ""{\""objects\"":[]}"" }");

        var client = new FixtureLlmClient(dir);
        var first = await client.CompleteAsync(new LlmRequest("please trigger broken json", null, null));
        Assert.Equal("broken_json", first.FixtureId);

        var repaired = await client.CompleteAsync(new LlmRequest("please trigger broken json", first.Text, null));

        Assert.Equal("broken_json_fixed", repaired.FixtureId);
        Assert.Equal("{\"objects\":[]}", repaired.Text);
    }

    [Fact]
    public async Task RepairCallReturnsSameResponseWhenFixtureHasNoRepairPair()
    {
        var dir = CreateTempFixturesDir();
        WriteFixture(dir, "unrepairable.json", @"{ ""id"": ""unrepairable"", ""keywords"": [""unrepairable""], ""example_prompt"": ""trigger unrepairable failure"", ""repair_fixture"": null, ""response"": ""not json at all"" }");

        var client = new FixtureLlmClient(dir);
        var first = await client.CompleteAsync(new LlmRequest("please trigger unrepairable failure", null, null));
        Assert.Equal("unrepairable", first.FixtureId);

        var repaired = await client.CompleteAsync(new LlmRequest("please trigger unrepairable failure", first.Text, null));

        Assert.Equal("unrepairable", repaired.FixtureId);
        Assert.Equal("not json at all", repaired.Text);
    }

    [Fact]
    public async Task RepairCallWithDanglingRepairFixtureId_ThrowsNamingFixtureAndMissingTarget()
    {
        var dir = CreateTempFixturesDir();
        WriteFixture(dir, "broken.json", @"{ ""id"": ""broken"", ""keywords"": [""broken""], ""example_prompt"": ""trigger broken"", ""repair_fixture"": ""does_not_exist"", ""response"": ""not json"" }");

        var client = new FixtureLlmClient(dir);
        var first = await client.CompleteAsync(new LlmRequest("please trigger broken", null, null));
        Assert.Equal("broken", first.FixtureId);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.CompleteAsync(new LlmRequest("please trigger broken", first.Text, null)));

        Assert.Contains("broken", ex.Message);
        Assert.Contains("does_not_exist", ex.Message);
    }
}
