# Ledger and Search

Two libraries under `src/Libraries`. Neither references `Item`, so any site on this base can use them.

## Ledger (`RedGraniteCms.Ledger`)

An append-only table of events and series. One row records one thing that happened.

| Column | Use |
|---|---|
| `Kind` | Registered category: `enquiry`, `fx-rate`, `price-change`, `audit` |
| `SubjectItemId` | The Item the entry concerns |
| `Key` | Natural key inside the Kind: a currency code, an enquiry id, a field name |
| `OccurredAt`, `RecordedAt` | When it happened and when it was written |
| `Number`, `Text` | A queryable amount and a short label |
| `Data` | `jsonb` for everything else |
| `ActorId` | The user, tool or system that wrote it |
| `ExpiresAt` | Retention date. A daily job deletes expired rows |

Rules the code enforces:

- A site registers the Kinds it accepts. An unregistered Kind throws `UnknownLedgerKindException`.
- Each Kind declares what it needs (`RequireKey`, `RequireNumber`, `RequiredData`) and a retention period.
- An edit to a saved entry throws. A delete throws unless the entry has expired.
- The current value of anything is the newest entry for its Kind and Key: `ledger.LatestAsync("fx-rate", "USD")`.

Wire-up:

```csharp
// Program.cs
builder.Services.AddLedger<AppDbContext>(kinds =>
{
    kinds.Register(new LedgerKindDefinition("fx-rate") { RequireKey = true, RequireNumber = true });
    kinds.Register(new LedgerKindDefinition("enquiry") { RequireKey = true, RequiredData = new[] { "email" }, RetentionDays = 730 });
});

// DbContext options and OnModelCreating
options.UseLedger();
modelBuilder.ConfigureLedger();
```

## Search (`RedGraniteCms.Search`)

One derived table, `SearchDocuments`, for every searchable thing on every site that shares the database.
The table is rebuildable: `ReindexSiteAsync` regenerates it from the source data.

Generic filter slots, allocated up front so a new filter needs no migration:

| Slots | Type | Use |
|---|---|---|
| `Term1` to `Term10` | `text[]` | Multi-value labels: developer, district, status, tags |
| `Num1` to `Num10` | `numeric` | Ranges and sorting: price, area, bedrooms |
| `Date1` to `Date5` | `timestamptz` | Turnover date, last checked |
| `Flag1` to `Flag5` | `boolean` | Ready for occupancy, featured |
| `Extras` | `jsonb` | Display-only values for result cards. Never filtered |

A `SearchSchema` gives each slot a name per content type, so one name can map to different slots on different types.

```csharp
builder.Services.AddSearch<AppDbContext>(schemas => schemas
    .ForSite("philpropertyguide")
        .ForType("project", t => t
            .Term(1, "developer").Term(2, "district").Term(3, "status")
            .Number(1, "priceMinPhp").Number(2, "areaMinM2")
            .Date(1, "turnoverDate").Flag(1, "rfo"))
        .ForType("guide", t => t.Term(1, "topic").Term(2, "country"))
        .ForAnyType(t => t.Term(1, "tag")));
```

Rows are written through `SearchDocumentBuilder`, which throws on an undeclared name or a value of the wrong kind.
Queries use `SearchRequest`; the SQL builder takes column names from the schema only and passes every value as a parameter.

Indexes for slots a schema uses are created at startup (`SearchSlotIndexes`). Unused slots get no index.

Known limits in this first version:

- Distance uses a bounding box plus a haversine check on `Latitude` and `Longitude`. Move to a PostGIS `geography` column when you need polygons.
- No facet counts yet.
- Ranking is `ts_rank` times `Boost`, with the single text search configuration in `SearchOptions` (default `english`).
- The search query runs as raw SQL inside EF's `FromSqlRaw`. PostgreSQL keeps the inner `ORDER BY` in practice, and an integration test covers it.
