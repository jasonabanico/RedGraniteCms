namespace RedGraniteCms.Search;

public enum SearchSort { Relevance, Newest, Oldest, Updated }

/// <summary>Matches rows where the term attribute holds at least one of the values.</summary>
public sealed record TermFilter(string Attribute, IReadOnlyList<string> AnyOf);

public sealed record RangeFilter(string Attribute, decimal? Min = null, decimal? Max = null);

public sealed record DateRangeFilter(string Attribute, DateTimeOffset? From = null, DateTimeOffset? To = null);

public sealed record FlagFilter(string Attribute, bool Value);

public sealed record GeoFilter(double Latitude, double Longitude, double RadiusMetres);

/// <summary>Orders by a number attribute. Needs the attribute to share one column across the searched content types.</summary>
public sealed record NumberSort(string Attribute, bool Descending = false);

public sealed record SearchRequest(string SiteKey)
{
    public string? Text { get; init; }
    public IReadOnlyList<string>? ContentTypes { get; init; }
    public string? Language { get; init; }

    public IReadOnlyList<TermFilter> Terms { get; init; } = Array.Empty<TermFilter>();
    public IReadOnlyList<RangeFilter> Ranges { get; init; } = Array.Empty<RangeFilter>();
    public IReadOnlyList<DateRangeFilter> DateRanges { get; init; } = Array.Empty<DateRangeFilter>();
    public IReadOnlyList<FlagFilter> Flags { get; init; } = Array.Empty<FlagFilter>();
    public GeoFilter? Near { get; init; }

    public SearchSort Sort { get; init; } = SearchSort.Relevance;
    public NumberSort? OrderByNumber { get; init; }

    /// <summary>Access keys the caller holds. Rows marked private appear only when their key is in this list.</summary>
    public IReadOnlyList<string> AccessKeys { get; init; } = Array.Empty<string>();

    public int Skip { get; init; }
    public int Take { get; init; } = 20;
}

public sealed record SearchResult(IReadOnlyList<SearchDocument> Items, int Total);

public sealed class SearchOptions
{
    /// <summary>PostgreSQL text search configuration, such as "english" or "simple". Letters and underscores only.</summary>
    public string TextSearchConfig { get; set; } = "english";

    public int MaxTake { get; set; } = 100;

    internal void Validate()
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(TextSearchConfig, "^[a-z_]+$"))
            throw new InvalidOperationException("TextSearchConfig must contain only lower-case letters and underscores.");
    }
}
