namespace Mizan.Application.Abstractions;

/// <summary>A save broke a unique index, usually because two requests raced past the same check.</summary>
public sealed class UniqueConstraintException(string message, Exception inner) : Exception(message, inner);
