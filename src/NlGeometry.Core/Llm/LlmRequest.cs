namespace NlGeometry.Core.Llm;

public sealed record LlmRequest(string Prompt, string? PreviousResponse, IReadOnlyList<Diagnostic>? Diagnostics);
