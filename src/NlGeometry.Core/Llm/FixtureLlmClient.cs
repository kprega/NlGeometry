using System.Text.Json;
using System.Text.Json.Serialization;

namespace NlGeometry.Core.Llm;

public sealed class FixtureLlmClient : ILlmClient
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IReadOnlyList<FixtureRecord> _fixtures;
    private readonly IReadOnlyDictionary<string, FixtureRecord> _fixturesById;
    private readonly IReadOnlyDictionary<string, int> _keywordDocumentFrequency;
    private string? _lastServedFixtureId;

    public FixtureLlmClient(string fixturesDirectory)
    {
        var files = Directory.GetFiles(fixturesDirectory, "*.json", SearchOption.TopDirectoryOnly)
            .OrderBy(f => f, StringComparer.Ordinal);

        var fixtures = new List<FixtureRecord>();
        foreach (var file in files)
        {
            var json = File.ReadAllText(file);
            var fixture = JsonSerializer.Deserialize<FixtureRecord>(json, SerializerOptions);
            if (fixture is null)
            {
                throw new InvalidOperationException($"Fixture file '{file}' deserialized to null.");
            }
            fixtures.Add(fixture);
        }

        _fixtures = fixtures;
        _fixturesById = fixtures.ToDictionary(f => f.Id, StringComparer.Ordinal);
        _keywordDocumentFrequency = BuildDocumentFrequency(fixtures);
    }

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (request.PreviousResponse != null)
        {
            return Task.FromResult(ResolveRepair());
        }

        var best = ResolveBestMatch(request.Prompt);
        if (best is null)
        {
            var examples = string.Join("\n", _fixtures.Select(f => "- " + f.ExamplePrompt));
            var message = "No fixture matched this prompt. Try one of these example prompts:\n" + examples;
            return Task.FromResult(new LlmResponse(message, null));
        }

        _lastServedFixtureId = best.Id;
        return Task.FromResult(new LlmResponse(best.Response, best.Id));
    }

    private LlmResponse ResolveRepair()
    {
        if (_lastServedFixtureId is null || !_fixturesById.TryGetValue(_lastServedFixtureId, out var previous))
        {
            throw new InvalidOperationException("Repair call received before any fixture was served.");
        }

        var repairId = previous.RepairFixture ?? previous.Id;
        if (!_fixturesById.TryGetValue(repairId, out var repair))
        {
            throw new InvalidOperationException(
                $"Fixture '{previous.Id}' declares repair_fixture '{repairId}', but no fixture with that id exists.");
        }
        _lastServedFixtureId = repair.Id;
        return new LlmResponse(repair.Response, repair.Id);
    }

    private FixtureRecord? ResolveBestMatch(string prompt)
    {
        var normalizedPrompt = NormalizeWords(prompt);

        FixtureRecord? best = null;
        var bestScore = 0.0;

        foreach (var fixture in _fixtures)
        {
            var score = 0.0;
            foreach (var keyword in fixture.Keywords)
            {
                var normalizedKeyword = NormalizeWords(keyword);
                if (normalizedKeyword.Length == 0)
                {
                    continue;
                }
                if (MatchesKeyword(normalizedPrompt, normalizedKeyword))
                {
                    score += 1.0 / _keywordDocumentFrequency[normalizedKeyword];
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = fixture;
            }
        }

        return bestScore >= 0.5 ? best : null;
    }

    private static IReadOnlyDictionary<string, int> BuildDocumentFrequency(IReadOnlyList<FixtureRecord> fixtures)
    {
        var df = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var fixture in fixtures)
        {
            var distinctKeywords = fixture.Keywords
                .Select(NormalizeWords)
                .Where(k => k.Length > 0)
                .Distinct(StringComparer.Ordinal);

            foreach (var keyword in distinctKeywords)
            {
                df[keyword] = df.TryGetValue(keyword, out var count) ? count + 1 : 1;
            }
        }
        return df;
    }

    private static bool MatchesKeyword(string normalizedPrompt, string normalizedKeyword) =>
        (" " + normalizedPrompt + " ").Contains(" " + normalizedKeyword + " ", StringComparison.Ordinal);

    private static string NormalizeWords(string text)
    {
        var chars = text.ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : ' ')
            .ToArray();
        var words = new string(chars).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words);
    }

    private sealed record FixtureRecord(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("keywords")] IReadOnlyList<string> Keywords,
        [property: JsonPropertyName("example_prompt")] string ExamplePrompt,
        [property: JsonPropertyName("repair_fixture")] string? RepairFixture,
        [property: JsonPropertyName("response")] string Response);
}
