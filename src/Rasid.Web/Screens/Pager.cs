using Microsoft.AspNetCore.Http.Extensions;

namespace Rasid.Web.Screens;

/// <summary>"1 to 20 of 248" and previous/next links that keep the page's other filters.</summary>
public sealed record Pager(int Page, int PageSize, int Total, string Path, IReadOnlyDictionary<string, string?> Filters)
{
    public int First => Total == 0 ? 0 : ((Page - 1) * PageSize) + 1;
    public int Last => Math.Min(Page * PageSize, Total);
    public bool HasPrevious => Page > 1;
    public bool HasNext => Last < Total;

    /// <summary>Without a page number the link starts again at page 1, which is what a filter change needs.</summary>
    public string Url(int? page = null)
    {
        var query = new QueryBuilder();
        foreach (var (key, value) in Filters)
        {
            if (!string.IsNullOrEmpty(value))
            {
                query.Add(key, value);
            }
        }

        if (page is { } number)
        {
            query.Add("page", number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return Path + query.ToQueryString();
    }
}
