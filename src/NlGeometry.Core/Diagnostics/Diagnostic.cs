namespace NlGeometry.Core;

public sealed record Diagnostic(
    string Code,
    DiagnosticSeverity Severity,
    DiagnosticCategory Category,
    TextSpan? Span,
    string Message);
