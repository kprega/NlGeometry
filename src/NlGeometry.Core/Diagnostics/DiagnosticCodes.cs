namespace NlGeometry.Core;

/// <summary>
/// The complete set of diagnostic codes the pipeline can emit, one named constant per code.
/// The string values are a public contract -- they appear in Rhino command-line output and in
/// the README/DESIGN docs, and tests assert on the literal strings on purpose, so renaming a
/// constant is free but changing its value is a breaking change. NLG1xx codes are Syntactic
/// (eligible for the one repair retry); NLG2xx semantic-analysis and NLG3xx solver codes are
/// Semantic (rejected immediately -- see DESIGN.md, "Rejection and repair routing").
/// </summary>
public static class DiagnosticCodes
{
    // -- NLG1xx: syntactic (lexer, parser, and response-level failures) --

    /// <summary>General syntax violation: an unexpected character or token, a malformed escape
    /// sequence, or a missing name/value/separator where the grammar requires one.</summary>
    public const string SyntaxError = "NLG101";

    /// <summary>A string literal that reaches end-of-input or a newline before its closing
    /// quote.</summary>
    public const string UnterminatedString = "NLG102";

    /// <summary>A number immediately followed by a unit word (e.g. <c>5 units</c>) where a bare
    /// number is required.</summary>
    public const string NumberWithUnitWord = "NLG103";

    /// <summary>Warning, not an error: the same key appears twice in one JSON object; the later
    /// value replaces the earlier one and the run continues.</summary>
    public const string DuplicateKey = "NLG104";

    /// <summary>The response text contains no JSON object at all.</summary>
    public const string NoJsonObjectFound = "NLG105";

    /// <summary>Mocked-path resolution miss: no fixture scored at or above the threshold for
    /// this prompt. The message carries the example-prompts listing; the response text is never
    /// parsed and never retried.</summary>
    public const string NoFixtureMatched = "NLG106";

    /// <summary>A <c>/*</c> block comment that never closes before end-of-input.</summary>
    public const string UnterminatedBlockComment = "NLG107";

    // -- NLG2xx: semantic analysis (JSON tree -> scene IR) --

    /// <summary>An unrecognized object type, layout kind, or constraint type.</summary>
    public const string UnknownKind = "NLG201";

    /// <summary>A required field is missing or has the wrong JSON type (including
    /// <c>aligned_with</c> without an axis and a radial layout without a radius).</summary>
    public const string MissingRequiredField = "NLG202";

    /// <summary>A field is present but its value is invalid: a non-positive dimension, an
    /// unrecognized color/direction/axis, a grid whose rows*cols disagrees with count, or a
    /// fraction where a whole number is required.</summary>
    public const string InvalidValue = "NLG203";

    /// <summary>Two objects and/or layouts declare the same id (both kinds share one
    /// namespace).</summary>
    public const string DuplicateId = "NLG204";

    /// <summary>A constraint's subject or reference names an id the scene never defines; the
    /// message lists the known ids.</summary>
    public const string UnknownIdReference = "NLG205";

    /// <summary>The scene would expand to more than 500 placed objects.</summary>
    public const string ObjectCapExceeded = "NLG206";

    /// <summary>The LLM itself declared the request unsupported via
    /// <c>unsupported_request</c>.</summary>
    public const string UnsupportedRequest = "NLG207";

    // -- NLG3xx: constraint solving --

    /// <summary>Constraints form a dependency cycle; the message prints the cycle path.</summary>
    public const string ConstraintCycle = "NLG301";

    /// <summary>An <c>inside</c> subject is larger than its reference on at least one axis; the
    /// message prints both sizes.</summary>
    public const string InsideDoesNotFit = "NLG302";

    /// <summary>Two constraints hard-claim the same axis of the same subject; the message names
    /// both constraints and their line numbers.</summary>
    public const string ContradictoryConstraints = "NLG303";

    /// <summary>A constraint targets a member template consumed by a layout; the layout must be
    /// constrained instead.</summary>
    public const string ConstraintOnConsumedMember = "NLG304";

    /// <summary>Two layouts consume the same member template.</summary>
    public const string MemberConsumedTwice = "NLG305";
}
