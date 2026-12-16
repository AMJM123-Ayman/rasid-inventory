namespace Rasid.Application.Common;

/// <summary>Outcome of saving a catalog record (warehouse, item).</summary>
public abstract record SaveResult<T>
{
    public sealed record Saved(T Value) : SaveResult<T>;

    public sealed record NotFound : SaveResult<T>;

    public sealed record Duplicate : SaveResult<T>;

    /// <summary>Someone else saved the record after the caller read it.</summary>
    public sealed record Stale : SaveResult<T>;
}
