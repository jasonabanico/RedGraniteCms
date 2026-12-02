using System.Text.Json.Nodes;

namespace RedGraniteCms.Ledger;

/// <summary>
/// One thing that happened, recorded once and never edited: an enquiry, a rate, a price change,
/// an audit line. The current value of anything is the newest entry for its Kind and Key.
/// Rows are deleted only when <see cref="ExpiresAt"/> has passed (see <see cref="LedgerAppendOnlyInterceptor"/>).
/// </summary>
public sealed class LedgerEntry
{
    public Guid Id { get; private set; }

    /// <summary>Registered category, for example "enquiry", "fx-rate", "price-change", "audit".</summary>
    public string Kind { get; private set; } = string.Empty;

    /// <summary>The Item this entry concerns (a project, guide or unit type), when there is one.</summary>
    public string? SubjectItemId { get; private set; }

    /// <summary>Natural key within the Kind: a currency code, an enquiry id, a field name.</summary>
    public string? Key { get; private set; }

    /// <summary>When the event happened. Can differ from <see cref="RecordedAt"/> for back-filled data.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>When the row was written.</summary>
    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>A rate, price or amount, kept in a column so range queries work.</summary>
    public decimal? Number { get; private set; }

    /// <summary>A short label: a currency code, a status, an action.</summary>
    public string? Text { get; private set; }

    /// <summary>Everything else for this Kind.</summary>
    public JsonObject Data { get; private set; } = new();

    /// <summary>The user, tool or system that wrote the entry.</summary>
    public string? ActorId { get; private set; }

    /// <summary>Retention date for Kinds that hold personal data. Null keeps the row.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    private LedgerEntry() { } // EF Core

    internal static LedgerEntry Create(LedgerDraft draft, DateTimeOffset occurredAt, DateTimeOffset recordedAt, DateTimeOffset? expiresAt) => new()
    {
        Id = Guid.NewGuid(),
        Kind = draft.Kind,
        SubjectItemId = draft.SubjectItemId,
        Key = draft.Key,
        OccurredAt = occurredAt.ToUniversalTime(),
        RecordedAt = recordedAt.ToUniversalTime(),
        Number = draft.Number,
        Text = draft.Text,
        Data = draft.Data is null ? new JsonObject() : (JsonObject)JsonNode.Parse(draft.Data.ToJsonString())!,
        ActorId = draft.ActorId,
        ExpiresAt = expiresAt?.ToUniversalTime(),
    };
}

/// <summary>What a caller supplies to record an entry.</summary>
public sealed record LedgerDraft(
    string Kind,
    string? SubjectItemId = null,
    string? Key = null,
    DateTimeOffset? OccurredAt = null,
    decimal? Number = null,
    string? Text = null,
    JsonObject? Data = null,
    string? ActorId = null,
    DateTimeOffset? ExpiresAt = null);

/// <summary>A history query. Results are newest first unless <see cref="NewestFirst"/> is false.</summary>
public sealed record LedgerQuery(
    string Kind,
    string? Key = null,
    string? SubjectItemId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Skip = 0,
    int Take = 100,
    bool NewestFirst = true);
