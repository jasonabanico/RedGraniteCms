# Porting list

The base is RedGraniteCms, built from RedGraniteCms. Generic code lives here. LocalHubs and Phil Property Guide take it from here.
Each row is one hand port. Mark the commit on each side when it lands.

Directions: **Base** = this repo. **LH** = LocalHubs.

## Done in the base

| Item | Notes |
|---|---|
| Upgrade to .NET 10, package versions to match LocalHubs (EF Core 10.0.12, Npgsql 10.0.3, HotChocolate 13.9.16) | Not built. Restore and build first |
| PostgreSQL only | SQLite code, SQLite migration and snake-case naming removed |
| Ledger library and tests | `src/Libraries/RedGraniteCms.Ledger` |
| Search library and tests | `src/Libraries/RedGraniteCms.Search`, with the Item mapper and sync in the Services project |

## Base needs next

| Item | Source | Notes |
|---|---|---|
| Initial migration | New | Run `dotnet ef migrations add InitialCreate` (see README). The Api refuses to start without migrations |
| `ItemRelationship` table | LH | Removes the one-parent limit |
| `ItemTags` join table | LH | Tags become searchable by SQL. The base keeps them in a JSON column today |
| Audit user stamping in `SaveChanges` | LH (`EntityBase`, `AppDbContext`) | Replaces passing the user into each call |
| Resource authorisation service | LH (`IResourceAuthorizationService`) | |
| Per-parent slug scoping | LH (`SchemaUpgrades`, `ItemService`) | Declare the scope per content type in the module, not as enum numbers in SQL |
| Enquiry sender | LH (`IEnquirySender`, `SmtpEnquirySender`) | |
| Single host (site and API in one process) | LH (`LocalHubs.Web/Program.cs`) | The base still runs two processes |
| Machine access for the local tool | New | Client-credentials scope that writes drafts and cannot publish |
| Upload endpoint and storage interface | New | Local disk first |
| Ledger and Search GraphQL queries for the admin | New | |
| Search facet counts | New | |
| PostGIS location column | New | Replace latitude and longitude when polygons are needed |

## LocalHubs takes from the base

| Item | Notes |
|---|---|
| EF migrations | Greenfield: drop `SchemaUpgrades.cs`, generate one clean `InitialCreate` |
| `PublishedAt`, `PublishedBy`, `Language` on Item, with `Publish()` | |
| String content type in place of the `ItemType` enum | |
| `ContentEntity` and `AuditableEntity` split | |
| Ledger and Search libraries | Write a LocalHubs `ISearchMapper` per module |
| GraphQL integration tests | |
| Data from `LocalHubs/backups/2026-12-01` | See `MIGRATION-NOTES.md` in that folder |

## Decisions recorded

- Storage model: **Item** for content, **LedgerEntry** for events and series, **SearchDocument** as a derived table.
- Libraries do not reference `Item`.
- RedGraniteCms authenticates with its own JWT and ASP.NET Identity, not Azure AD (the README says Azure AD; `Program.cs` does not use it).
