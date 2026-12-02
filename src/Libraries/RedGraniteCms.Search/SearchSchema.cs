namespace RedGraniteCms.Search;

public enum SlotKind { Term, Number, Date, Flag }

/// <summary>One named filter on a content type, stored in a numbered slot.</summary>
public sealed record SearchAttribute(string Name, SlotKind Kind, int Slot, string? Label = null)
{
    /// <summary>The column that holds this attribute, for example "Term2" or "Num1".</summary>
    public string Column => Kind switch
    {
        SlotKind.Term => $"Term{Slot}",
        SlotKind.Number => $"Num{Slot}",
        SlotKind.Date => $"Date{Slot}",
        _ => $"Flag{Slot}",
    };
}

/// <summary>The attributes one content type exposes on one site.</summary>
public sealed class SearchTypeSchema
{
    public const string AnyType = "*";

    private readonly Dictionary<string, SearchAttribute> _byName;

    internal SearchTypeSchema(string siteKey, string contentType, IReadOnlyList<SearchAttribute> attributes)
    {
        SiteKey = siteKey;
        ContentType = contentType;
        Attributes = attributes;
        _byName = attributes.ToDictionary(a => a.Name, StringComparer.Ordinal);
    }

    public string SiteKey { get; }

    /// <summary>The content type, or <see cref="AnyType"/> for the fallback used by types without a schema of their own.</summary>
    public string ContentType { get; }

    public IReadOnlyList<SearchAttribute> Attributes { get; }

    public bool TryGet(string name, out SearchAttribute attribute) => _byName.TryGetValue(name, out attribute!);

    public SearchAttribute Get(string name, SlotKind kind)
    {
        if (!_byName.TryGetValue(name, out var attribute))
            throw new SearchSchemaException($"Attribute '{name}' is not declared for {SiteKey}/{ContentType}.");
        if (attribute.Kind != kind)
            throw new SearchSchemaException($"Attribute '{name}' on {SiteKey}/{ContentType} is a {attribute.Kind} attribute, not {kind}.");
        return attribute;
    }
}

public sealed class SearchSchemaException : Exception
{
    public SearchSchemaException(string message) : base(message) { }
}

/// <summary>All schemas, keyed by site and content type.</summary>
public sealed class SearchSchemaRegistry
{
    private readonly Dictionary<(string Site, string Type), SearchTypeSchema> _schemas = new();

    internal SearchSchemaRegistry(IEnumerable<SearchTypeSchema> schemas)
    {
        foreach (var schema in schemas)
            _schemas.Add((schema.SiteKey, schema.ContentType), schema);
    }

    public IEnumerable<SearchTypeSchema> All => _schemas.Values;

    public IReadOnlyList<SearchTypeSchema> ForSite(string siteKey) =>
        _schemas.Values.Where(s => s.SiteKey == siteKey).ToList();

    /// <summary>The schema for a type, or the site's fallback schema, or null when the site has neither.</summary>
    public SearchTypeSchema? Resolve(string siteKey, string contentType) =>
        _schemas.TryGetValue((siteKey, contentType), out var exact) ? exact
        : _schemas.TryGetValue((siteKey, SearchTypeSchema.AnyType), out var any) ? any
        : null;

    public static SearchSchemaBuilder Build() => new();
}

public sealed class SearchSchemaBuilder
{
    private readonly List<SearchTypeSchema> _schemas = new();

    public SiteSchemaBuilder ForSite(string siteKey)
    {
        if (string.IsNullOrWhiteSpace(siteKey))
            throw new ArgumentException("Site key is required.", nameof(siteKey));
        return new SiteSchemaBuilder(this, siteKey);
    }

    public SearchSchemaRegistry Create() => new(_schemas);

    internal void Add(SearchTypeSchema schema)
    {
        if (_schemas.Any(s => s.SiteKey == schema.SiteKey && s.ContentType == schema.ContentType))
            throw new SearchSchemaException($"A schema for {schema.SiteKey}/{schema.ContentType} is already declared.");
        _schemas.Add(schema);
    }

    public sealed class SiteSchemaBuilder
    {
        private readonly SearchSchemaBuilder _owner;
        private readonly string _siteKey;

        internal SiteSchemaBuilder(SearchSchemaBuilder owner, string siteKey)
        {
            _owner = owner;
            _siteKey = siteKey;
        }

        public SiteSchemaBuilder ForType(string contentType, Action<TypeSchemaBuilder> declare)
        {
            if (string.IsNullOrWhiteSpace(contentType))
                throw new ArgumentException("Content type is required.", nameof(contentType));

            var type = new TypeSchemaBuilder(_siteKey, contentType);
            declare(type);
            _owner.Add(type.Create());
            return this;
        }

        /// <summary>Declares the schema used by any content type that has none of its own.</summary>
        public SiteSchemaBuilder ForAnyType(Action<TypeSchemaBuilder> declare) => ForType(SearchTypeSchema.AnyType, declare);

        public SearchSchemaBuilder Done() => _owner;
    }

    public sealed class TypeSchemaBuilder
    {
        private readonly string _siteKey;
        private readonly string _contentType;
        private readonly List<SearchAttribute> _attributes = new();

        internal TypeSchemaBuilder(string siteKey, string contentType)
        {
            _siteKey = siteKey;
            _contentType = contentType;
        }

        public TypeSchemaBuilder Term(int slot, string name, string? label = null) => Add(SlotKind.Term, slot, name, label, SearchLimits.TermSlots);
        public TypeSchemaBuilder Number(int slot, string name, string? label = null) => Add(SlotKind.Number, slot, name, label, SearchLimits.NumberSlots);
        public TypeSchemaBuilder Date(int slot, string name, string? label = null) => Add(SlotKind.Date, slot, name, label, SearchLimits.DateSlots);
        public TypeSchemaBuilder Flag(int slot, string name, string? label = null) => Add(SlotKind.Flag, slot, name, label, SearchLimits.FlagSlots);

        private TypeSchemaBuilder Add(SlotKind kind, int slot, string name, string? label, int max)
        {
            var where = $"{_siteKey}/{_contentType}";
            if (string.IsNullOrWhiteSpace(name))
                throw new SearchSchemaException($"An attribute on {where} has no name.");
            if (slot < 1 || slot > max)
                throw new SearchSchemaException($"{kind} slot {slot} on {where} is outside 1 to {max}.");
            if (_attributes.Any(a => a.Name == name))
                throw new SearchSchemaException($"Attribute '{name}' is declared twice on {where}.");
            if (_attributes.Any(a => a.Kind == kind && a.Slot == slot))
                throw new SearchSchemaException($"{kind} slot {slot} on {where} is used by '{_attributes.First(a => a.Kind == kind && a.Slot == slot).Name}' and '{name}'.");

            _attributes.Add(new SearchAttribute(name, kind, slot, label));
            return this;
        }

        internal SearchTypeSchema Create() => new(_siteKey, _contentType, _attributes.ToList());
    }
}
