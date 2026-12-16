namespace Mizan.Application.Common;

public sealed record PageRequest(int Page = 1, int PageSize = PageRequest.DefaultSize)
{
    public const int DefaultSize = 20;
    public const int MaxSize = 100;

    public int Page { get; } = Math.Max(1, Page);
    public int PageSize { get; } = Math.Clamp(PageSize, 1, MaxSize);
    public int Skip => (Page - 1) * PageSize;
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
