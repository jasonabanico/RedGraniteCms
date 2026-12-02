using System.Globalization;
using Npgsql;

namespace RedGraniteCms.Search;

/// <summary>The SQL for one search, with values kept apart from the text.</summary>
public sealed class SearchSql
{
    private readonly List<KeyValuePair<string, object?>> _where;
    private readonly int _take;
    private readonly int _skip;

    internal SearchSql(string select, string count, List<KeyValuePair<string, object?>> where, int take, int skip)
    {
        Select = select;
        Count = count;
        _where = where;
        _take = take;
        _skip = skip;
    }

    public string Select { get; }
    public string Count { get; }

    /// <summary>New parameter objects on each call, because a parameter instance can belong to one command only.</summary>
    public object[] SelectParameters() =>
        _where.Select(p => (object)new NpgsqlParameter(p.Key, p.Value))
            .Concat(new object[] { new NpgsqlParameter("take", _take), new NpgsqlParameter("skip", _skip) })
            .ToArray();

    public object[] CountParameters() => _where.Select(p => (object)new NpgsqlParameter(p.Key, p.Value)).ToArray();
}

/// <summary>
/// Builds the search query as SQL. Column names come only from the schema (Term1, Num2 and so on) and values are
/// always parameters, so nothing a caller types reaches the SQL text.
/// </summary>
public static class SearchSqlBuilder
{
    public const string Table = "SearchDocuments";

    private sealed record Scope(SearchTypeSchema? Schema, string Predicate);

    public static SearchSql Build(SearchRequest request, SearchSchemaRegistry schemas, SearchOptions options)
    {
        var p = new List<KeyValuePair<string, object?>>();
        string Param(object? value)
        {
            var name = "p" + p.Count.ToString(CultureInfo.InvariantCulture);
            p.Add(new KeyValuePair<string, object?>(name, value));
            return "@" + name;
        }

        var where = new List<string> { $"d.\"SiteKey\" = {Param(request.SiteKey)}" };

        // Visibility: public rows, plus private rows whose access key the caller holds.
        where.Add(request.AccessKeys.Count == 0
            ? $"d.\"Visibility\" = '{SearchVisibility.Public}'"
            : $"(d.\"Visibility\" = '{SearchVisibility.Public}' OR d.\"AccessKey\" = ANY({Param(request.AccessKeys.ToArray())}))");

        if (!string.IsNullOrWhiteSpace(request.Language))
            where.Add($"d.\"Language\" = {Param(request.Language)}");

        if (request.ContentTypes is { Count: > 0 })
            where.Add($"d.\"ContentType\" = ANY({Param(request.ContentTypes.ToArray())})");

        string? tsQuery = null;
        if (!string.IsNullOrWhiteSpace(request.Text))
        {
            tsQuery = $"websearch_to_tsquery('{options.TextSearchConfig}', {Param(request.Text)})";
            where.Add($"d.\"SearchVector\" @@ {tsQuery}");
        }

        var scopes = BuildScopes(request, schemas, Param);

        foreach (var f in request.Terms)
        {
            if (f.AnyOf.Count == 0) continue;
            var values = Param(f.AnyOf.ToArray());
            where.Add(ForAttribute(scopes, f.Attribute, SlotKind.Term, col => $"d.\"{col}\" && {values}"));
        }

        foreach (var f in request.Ranges)
        {
            if (f.Min is null && f.Max is null) continue;
            var min = f.Min is null ? null : Param(f.Min.Value);
            var max = f.Max is null ? null : Param(f.Max.Value);
            where.Add(ForAttribute(scopes, f.Attribute, SlotKind.Number, col => Range(col, min, max)));
        }

        foreach (var f in request.DateRanges)
        {
            if (f.From is null && f.To is null) continue;
            var from = f.From is null ? null : Param(f.From.Value.ToUniversalTime());
            var to = f.To is null ? null : Param(f.To.Value.ToUniversalTime());
            where.Add(ForAttribute(scopes, f.Attribute, SlotKind.Date, col => Range(col, from, to)));
        }

        foreach (var f in request.Flags)
        {
            var value = Param(f.Value);
            where.Add(ForAttribute(scopes, f.Attribute, SlotKind.Flag, col => $"d.\"{col}\" = {value}"));
        }

        if (request.Near is { } near)
        {
            if (near.RadiusMetres <= 0) throw new ArgumentOutOfRangeException(nameof(request), "Radius must be above zero.");

            var lat = Param(near.Latitude);
            var lng = Param(near.Longitude);
            var radius = Param(near.RadiusMetres);

            // A bounding box lets an index on the coordinates trim rows before the exact distance check.
            var dLat = near.RadiusMetres / 111_320.0;
            var latLow = Param(near.Latitude - dLat);
            var latHigh = Param(near.Latitude + dLat);
            where.Add($"d.\"Latitude\" BETWEEN {latLow} AND {latHigh}");

            var cosLat = Math.Cos(near.Latitude * Math.PI / 180.0);
            if (cosLat > 0.01)
            {
                var dLng = near.RadiusMetres / (111_320.0 * cosLat);
                where.Add($"d.\"Longitude\" BETWEEN {Param(near.Longitude - dLng)} AND {Param(near.Longitude + dLng)}");
            }

            where.Add(
                "(6371000 * 2 * asin(sqrt(" +
                $"power(sin(radians(d.\"Latitude\" - {lat}) / 2), 2) + " +
                $"cos(radians({lat})) * cos(radians(d.\"Latitude\")) * power(sin(radians(d.\"Longitude\" - {lng}) / 2), 2)" +
                $"))) <= {radius}");
        }

        var whereSql = string.Join("\n  AND ", where);
        var order = OrderBy(request, scopes, tsQuery);
        var take = Math.Clamp(request.Take, 1, options.MaxTake);
        var skip = Math.Max(0, request.Skip);

        var select = $"SELECT d.* FROM \"{Table}\" d\nWHERE {whereSql}\nORDER BY {order}\nLIMIT @take OFFSET @skip";
        var count = $"SELECT count(*)::int AS \"Value\" FROM \"{Table}\" d\nWHERE {whereSql}";
        return new SearchSql(select, count, p, take, skip);
    }

    private static string Range(string column, string? low, string? high) =>
        (low, high) switch
        {
            (not null, not null) => $"d.\"{column}\" BETWEEN {low} AND {high}",
            (not null, null) => $"d.\"{column}\" >= {low}",
            _ => $"d.\"{column}\" <= {high}",
        };

    /// <summary>
    /// The content types a search covers, each with the schema that gives its slots meaning. A filter applies through
    /// every scope that declares the attribute, so one name can map to different slots on different content types.
    /// </summary>
    private static List<Scope> BuildScopes(SearchRequest request, SearchSchemaRegistry schemas, Func<object?, string> param)
    {
        var scopes = new List<Scope>();

        if (request.ContentTypes is { Count: > 0 })
        {
            foreach (var group in request.ContentTypes.Distinct().GroupBy(t => schemas.Resolve(request.SiteKey, t)))
                scopes.Add(new Scope(group.Key, $"d.\"ContentType\" = ANY({param(group.ToArray())})"));
            return scopes;
        }

        var explicitSchemas = schemas.ForSite(request.SiteKey).Where(s => s.ContentType != SearchTypeSchema.AnyType).ToList();
        foreach (var schema in explicitSchemas)
            scopes.Add(new Scope(schema, $"d.\"ContentType\" = {param(schema.ContentType)}"));

        var fallback = schemas.ForSite(request.SiteKey).FirstOrDefault(s => s.ContentType == SearchTypeSchema.AnyType);
        if (fallback is not null)
        {
            var others = explicitSchemas.Select(s => s.ContentType).ToArray();
            scopes.Add(new Scope(fallback, others.Length == 0 ? "TRUE" : $"d.\"ContentType\" <> ALL({param(others)})"));
        }

        return scopes;
    }

    private static string ForAttribute(List<Scope> scopes, string attribute, SlotKind kind, Func<string, string> condition)
    {
        var branches = new List<string>();
        var declared = false;
        foreach (var scope in scopes)
        {
            if (scope.Schema is null || !scope.Schema.TryGet(attribute, out _)) continue;
            declared = true;
            var attr = scope.Schema.Get(attribute, kind);
            branches.Add($"({scope.Predicate} AND {condition(attr.Column)})");
        }

        if (!declared)
            return "FALSE"; // no searched content type declares this attribute, so nothing can match it

        return "(" + string.Join(" OR ", branches) + ")";
    }

    private static string OrderBy(SearchRequest request, List<Scope> scopes, string? tsQuery)
    {
        if (request.OrderByNumber is { } byNumber)
        {
            var columns = scopes
                .Where(s => s.Schema is not null && s.Schema.TryGet(byNumber.Attribute, out _))
                .Select(s => s.Schema!.Get(byNumber.Attribute, SlotKind.Number).Column)
                .Distinct()
                .ToList();

            if (columns.Count != 1)
                throw new SearchSchemaException($"Cannot sort by '{byNumber.Attribute}': the searched content types do not share one column for it.");

            return $"d.\"{columns[0]}\" {(byNumber.Descending ? "DESC" : "ASC")} NULLS LAST, d.\"ItemId\"";
        }

        return request.Sort switch
        {
            SearchSort.Newest => "d.\"PublishedAt\" DESC, d.\"ItemId\"",
            SearchSort.Oldest => "d.\"PublishedAt\" ASC, d.\"ItemId\"",
            SearchSort.Updated => "d.\"UpdatedAt\" DESC, d.\"ItemId\"",
            _ => tsQuery is null
                ? "d.\"Boost\" DESC, d.\"PublishedAt\" DESC, d.\"ItemId\""
                : $"ts_rank(d.\"SearchVector\", {tsQuery}) * d.\"Boost\" DESC, d.\"PublishedAt\" DESC, d.\"ItemId\"",
        };
    }
}
