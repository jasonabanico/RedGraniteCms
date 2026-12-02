using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace RedGraniteCms.Ledger.Tests;

public class LedgerTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestDb : DbContext
    {
        public TestDb(DbContextOptions<TestDb> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ConfigureLedger();
    }

    private static (TestDb Db, LedgerService<TestDb> Ledger, ManualClock Clock) Create()
    {
        var clock = new ManualClock();
        var options = new DbContextOptionsBuilder<TestDb>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .UseLedger(clock)
            .Options;
        var db = new TestDb(options);

        var kinds = new LedgerKindRegistry()
            .Register(new LedgerKindDefinition("fx-rate") { RequireKey = true, RequireNumber = true })
            .Register(new LedgerKindDefinition("enquiry") { RequireKey = true, RequiredData = new[] { "email" }, RetentionDays = 30 })
            .Register(new LedgerKindDefinition("audit"));

        return (db, new LedgerService<TestDb>(db, kinds, clock), clock);
    }

    [Fact]
    public async Task Append_StoresTheEntryWithItsFields()
    {
        var (_, ledger, clock) = Create();

        var entry = await ledger.AppendAsync(new LedgerDraft("fx-rate", Key: "USD", Number: 58.1m, Text: "daily", ActorId: "system"));

        entry.Kind.Should().Be("fx-rate");
        entry.Key.Should().Be("USD");
        entry.Number.Should().Be(58.1m);
        entry.OccurredAt.Should().Be(clock.Now);
        entry.RecordedAt.Should().Be(clock.Now);
        entry.ExpiresAt.Should().BeNull();
    }

    [Fact]
    public async Task Append_RefusesAnUnregisteredKind()
    {
        var (_, ledger, _) = Create();

        var act = () => ledger.AppendAsync(new LedgerDraft("surprise"));

        await act.Should().ThrowAsync<UnknownLedgerKindException>();
    }

    [Fact]
    public async Task Append_RefusesAnEntryThatBreaksTheKindRules()
    {
        var (_, ledger, _) = Create();

        var act = () => ledger.AppendAsync(new LedgerDraft("fx-rate", Key: "USD"));

        var ex = (await act.Should().ThrowAsync<LedgerValidationException>()).Which;
        ex.Problems.Should().Contain("Number is required.");
    }

    [Fact]
    public async Task Append_RequiresDataFieldsNamedByTheKind()
    {
        var (_, ledger, _) = Create();

        var act = () => ledger.AppendAsync(new LedgerDraft("enquiry", Key: "e1", Data: new JsonObject()));

        var ex = (await act.Should().ThrowAsync<LedgerValidationException>()).Which;
        ex.Problems.Should().Contain("Data.email is required.");
    }

    [Fact]
    public async Task Append_SetsExpiryFromTheKindRetention()
    {
        var (_, ledger, clock) = Create();

        var entry = await ledger.AppendAsync(new LedgerDraft("enquiry", Key: "e1", Data: new JsonObject { ["email"] = "a@b.c" }));

        entry.ExpiresAt.Should().Be(clock.Now.AddDays(30));
    }

    [Fact]
    public async Task Append_KeepsAnExplicitExpiry()
    {
        var (_, ledger, clock) = Create();
        var explicitExpiry = clock.Now.AddDays(5);

        var entry = await ledger.AppendAsync(new LedgerDraft("enquiry", Key: "e1", Data: new JsonObject { ["email"] = "a@b.c" }, ExpiresAt: explicitExpiry));

        entry.ExpiresAt.Should().Be(explicitExpiry);
    }

    [Fact]
    public async Task Latest_ReturnsTheNewestEntryForTheKey()
    {
        var (_, ledger, clock) = Create();
        await ledger.AppendAsync(new LedgerDraft("fx-rate", Key: "USD", Number: 57m, OccurredAt: clock.Now.AddDays(-2)));
        await ledger.AppendAsync(new LedgerDraft("fx-rate", Key: "USD", Number: 58m, OccurredAt: clock.Now.AddDays(-1)));
        await ledger.AppendAsync(new LedgerDraft("fx-rate", Key: "AUD", Number: 38m, OccurredAt: clock.Now));

        var latest = await ledger.LatestAsync("fx-rate", "USD");

        latest!.Number.Should().Be(58m);
    }

    [Fact]
    public async Task Latest_ReturnsNullWhenNothingMatches()
    {
        var (_, ledger, _) = Create();

        (await ledger.LatestAsync("fx-rate", "JPY")).Should().BeNull();
    }

    [Fact]
    public async Task History_FiltersByKeyAndDateAndOrdersNewestFirst()
    {
        var (_, ledger, clock) = Create();
        for (var i = 0; i < 5; i++)
            await ledger.AppendAsync(new LedgerDraft("fx-rate", Key: "USD", Number: 50 + i, OccurredAt: clock.Now.AddDays(-i)));
        await ledger.AppendAsync(new LedgerDraft("fx-rate", Key: "AUD", Number: 38m));

        var rows = await ledger.HistoryAsync(new LedgerQuery("fx-rate", Key: "USD", From: clock.Now.AddDays(-2)));

        rows.Select(r => r.Number).Should().Equal(50m, 51m, 52m);
    }

    [Fact]
    public async Task Purge_DeletesOnlyExpiredEntries()
    {
        var (db, ledger, clock) = Create();
        var data = new JsonObject { ["email"] = "a@b.c" };
        await ledger.AppendAsync(new LedgerDraft("enquiry", Key: "old", Data: data, ExpiresAt: clock.Now.AddDays(-1)));
        await ledger.AppendAsync(new LedgerDraft("enquiry", Key: "new", Data: data, ExpiresAt: clock.Now.AddDays(1)));
        await ledger.AppendAsync(new LedgerDraft("audit", Key: "forever"));

        var deleted = await ledger.PurgeExpiredAsync();

        deleted.Should().Be(1);
        (await db.Set<LedgerEntry>().Select(e => e.Key).ToListAsync()).Should().BeEquivalentTo(new[] { "new", "forever" });
    }

    [Fact]
    public async Task Interceptor_RefusesToEditAnEntry()
    {
        var (db, ledger, _) = Create();
        var entry = await ledger.AppendAsync(new LedgerDraft("audit", Key: "x"));

        db.Attach(entry);
        db.Entry(entry).Property(e => e.Text).CurrentValue = "edited";
        db.Entry(entry).Property(e => e.Text).IsModified = true;

        var act = () => db.SaveChangesAsync();

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*cannot be changed*");
    }

    [Fact]
    public async Task Interceptor_RefusesToDeleteAnEntryThatHasNotExpired()
    {
        var (db, ledger, _) = Create();
        var entry = await ledger.AppendAsync(new LedgerDraft("audit", Key: "x"));

        db.Remove(entry);

        var act = () => db.SaveChangesAsync();

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*only after they expire*");
    }

    [Fact]
    public void Registry_RefusesADuplicateKind()
    {
        var registry = new LedgerKindRegistry().Register(new LedgerKindDefinition("audit"));

        var act = () => registry.Register(new LedgerKindDefinition("audit"));

        act.Should().Throw<InvalidOperationException>();
    }
}
