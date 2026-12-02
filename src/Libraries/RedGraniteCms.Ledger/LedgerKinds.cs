namespace RedGraniteCms.Ledger;

/// <summary>Rules for one Kind of entry. A site registers the Kinds it uses at startup.</summary>
public sealed class LedgerKindDefinition
{
    public LedgerKindDefinition(string kind)
    {
        if (string.IsNullOrWhiteSpace(kind) || kind.Length > 64)
            throw new ArgumentException("Kind must be 1 to 64 characters.", nameof(kind));
        Kind = kind;
    }

    public string Kind { get; }
    public bool RequireSubject { get; init; }
    public bool RequireKey { get; init; }
    public bool RequireNumber { get; init; }
    public bool RequireText { get; init; }

    /// <summary>Names that must exist in <see cref="LedgerDraft.Data"/>.</summary>
    public IReadOnlyList<string> RequiredData { get; init; } = Array.Empty<string>();

    /// <summary>Days to keep an entry that has no ExpiresAt of its own. Null keeps entries indefinitely.</summary>
    public int? RetentionDays { get; init; }

    /// <summary>Extra checks. Return one message per problem.</summary>
    public Func<LedgerDraft, IEnumerable<string>>? Validate { get; init; }

    internal IReadOnlyList<string> Check(LedgerDraft draft)
    {
        var problems = new List<string>();
        if (RequireSubject && string.IsNullOrWhiteSpace(draft.SubjectItemId)) problems.Add("SubjectItemId is required.");
        if (RequireKey && string.IsNullOrWhiteSpace(draft.Key)) problems.Add("Key is required.");
        if (RequireNumber && draft.Number is null) problems.Add("Number is required.");
        if (RequireText && string.IsNullOrWhiteSpace(draft.Text)) problems.Add("Text is required.");
        foreach (var name in RequiredData)
            if (draft.Data is null || !draft.Data.ContainsKey(name)) problems.Add($"Data.{name} is required.");
        if (Validate is not null) problems.AddRange(Validate(draft));
        return problems;
    }
}

public sealed class LedgerValidationException : Exception
{
    public LedgerValidationException(string kind, IReadOnlyList<string> problems)
        : base($"Ledger entry of kind '{kind}' is not valid: {string.Join(" ", problems)}") { Problems = problems; }

    public IReadOnlyList<string> Problems { get; }
}

public sealed class UnknownLedgerKindException : Exception
{
    public UnknownLedgerKindException(string kind) : base($"Ledger kind '{kind}' is not registered.") { }
}

/// <summary>The Kinds a site accepts. Entries of any other Kind are refused.</summary>
public sealed class LedgerKindRegistry
{
    private readonly Dictionary<string, LedgerKindDefinition> _kinds = new(StringComparer.Ordinal);

    public LedgerKindRegistry Register(LedgerKindDefinition definition)
    {
        if (!_kinds.TryAdd(definition.Kind, definition))
            throw new InvalidOperationException($"Ledger kind '{definition.Kind}' is already registered.");
        return this;
    }

    public bool TryGet(string kind, out LedgerKindDefinition definition) => _kinds.TryGetValue(kind, out definition!);

    public LedgerKindDefinition Get(string kind) =>
        _kinds.TryGetValue(kind, out var d) ? d : throw new UnknownLedgerKindException(kind);

    public IReadOnlyCollection<LedgerKindDefinition> All => _kinds.Values;
}
