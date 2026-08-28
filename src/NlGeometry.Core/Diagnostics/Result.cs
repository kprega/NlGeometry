namespace NlGeometry.Core;

public sealed class Result<T>
{
    private readonly T _value;

    public bool IsSuccess { get; }

    public T Value
    {
        get
        {
            if (!IsSuccess)
            {
                throw new InvalidOperationException(
                    "Cannot access Value on a failed Result. Check IsSuccess first.");
            }
            return _value;
        }
    }

    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    private Result(bool isSuccess, T value, IReadOnlyList<Diagnostic> diagnostics)
    {
        IsSuccess = isSuccess;
        _value = value;
        Diagnostics = diagnostics;
    }

    public static Result<T> Ok(T value, IEnumerable<Diagnostic>? warnings = null) =>
        new(true, value, warnings?.ToArray() ?? Array.Empty<Diagnostic>());

    public static Result<T> Fail(params Diagnostic[] diagnostics) =>
        new(false, default!, diagnostics);

    public static Result<T> Fail(IEnumerable<Diagnostic> diagnostics) =>
        new(false, default!, diagnostics.ToArray());
}
