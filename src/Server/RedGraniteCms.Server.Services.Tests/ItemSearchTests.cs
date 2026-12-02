using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using RedGraniteCms.Search;
using RedGraniteCms.Server.Core.Interfaces;
using RedGraniteCms.Server.Core.Models;

namespace RedGraniteCms.Server.Services.Tests;

public class ItemSearchTests
{
    private const string Site = "test";

    private static readonly SearchSchemaRegistry Schemas = SearchSchemaRegistry.Build()
        .ForSite(Site).ForAnyType(t => t.Term(1, "tag")).Done()
        .Create();

    private static Item Published(string title = "Hello", string? slug = "hello", ItemVisibility visibility = ItemVisibility.Public,
        ItemStatus status = ItemStatus.Published, IEnumerable<string>? tags = null, JsonObject? metadata = null, string? content = null) =>
        Item.Create("owner", "guide", title, summary: "A summary", content: content, status: status, visibility: visibility,
            slug: slug, tags: tags, metadata: metadata);

    [Fact]
    public void Map_IndexesAPublishedPublicItem()
    {
        var doc = new ItemSearchMapper(Site).Map(Published(tags: new[] { "Condo", "Manila" }), Schemas);

        doc.Should().NotBeNull();
        doc!.Title.Should().Be("Hello");
        doc.Url.Should().Be("/guide/hello");
        doc.ContentType.Should().Be("guide");
        doc.Term1.Should().BeEquivalentTo(new[] { "Condo", "Manila" });
        doc.SearchText.Should().Contain("A summary").And.Contain("Condo");
    }

    [Theory]
    [InlineData(ItemStatus.Draft, ItemVisibility.Public)]
    [InlineData(ItemStatus.Archived, ItemVisibility.Public)]
    [InlineData(ItemStatus.Published, ItemVisibility.Private)]
    [InlineData(ItemStatus.Published, ItemVisibility.Authenticated)]
    [InlineData(ItemStatus.Published, ItemVisibility.Restricted)]
    public void Map_LeavesOutItemsThatAreNotPublishedAndPublic(ItemStatus status, ItemVisibility visibility)
    {
        new ItemSearchMapper(Site).Map(Published(status: status, visibility: visibility), Schemas).Should().BeNull();
    }

    [Fact]
    public void Map_LeavesOutAContentTypeTheSiteDidNotDeclare()
    {
        var schemas = SearchSchemaRegistry.Build().ForSite(Site).ForType("page", t => { }).Done().Create();

        new ItemSearchMapper(Site).Map(Published(), schemas).Should().BeNull();
    }

    [Fact]
    public void Map_StripsMarkupFromTheBody()
    {
        var doc = new ItemSearchMapper(Site).Map(Published(content: "<p>Pool <b>deck</b></p>"), Schemas)!;

        doc.SearchText.Should().Contain("Pool deck").And.NotContain("<");
    }

    [Fact]
    public void Map_FallsBackToTheIdWhenThereIsNoSlug()
    {
        var item = Published(slug: null);

        var doc = new ItemSearchMapper(Site).Map(item, Schemas)!;

        doc.Slug.Should().Be(item.Id.ToString("N"));
    }

    [Fact]
    public void Map_ReadsTheImageFromMetadata()
    {
        var og = new JsonObject { ["og"] = new JsonObject { ["image"] = "https://x/og.jpg" }, ["hero_image_url"] = "https://x/hero.jpg" };
        var heroOnly = new JsonObject { ["hero_image_url"] = "https://x/hero.jpg" };
        var broken = new JsonObject { ["og"] = "not an object" };

        new ItemSearchMapper(Site).Map(Published(metadata: og), Schemas)!.ImageUrl.Should().Be("https://x/og.jpg");
        new ItemSearchMapper(Site).Map(Published(metadata: heroOnly), Schemas)!.ImageUrl.Should().Be("https://x/hero.jpg");
        new ItemSearchMapper(Site).Map(Published(metadata: broken), Schemas)!.ImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task Sync_ReplacesTheRowForAPublishedItem()
    {
        var index = new Mock<ISearchIndex>();
        var sync = CreateSync(index);

        await sync.SyncAsync(Published());

        index.Verify(i => i.DeleteAsync(Site, It.IsAny<string>(), null, It.IsAny<CancellationToken>()), Times.Once);
        index.Verify(i => i.UpsertAsync(It.Is<SearchDocument>(d => d.Title == "Hello"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Sync_OnlyRemovesTheRowWhenTheItemIsNoLongerPublic()
    {
        var index = new Mock<ISearchIndex>();
        var sync = CreateSync(index);

        await sync.SyncAsync(Published(status: ItemStatus.Archived));

        index.Verify(i => i.DeleteAsync(Site, It.IsAny<string>(), null, It.IsAny<CancellationToken>()), Times.Once);
        index.Verify(i => i.UpsertAsync(It.IsAny<SearchDocument>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Sync_DoesNotThrowWhenTheIndexFails()
    {
        var index = new Mock<ISearchIndex>();
        index.Setup(i => i.DeleteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database is down"));
        var sync = CreateSync(index);

        var act = () => sync.SyncAsync(Published());

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ItemService_SyncsAfterAdd_AndRemovesAfterDelete()
    {
        var repository = new Mock<IItemRepository>();
        var search = new Mock<IItemSearchSync>();
        var item = Published();
        repository.Setup(r => r.AddItemAsync(item)).ReturnsAsync(item);
        repository.Setup(r => r.GetItemAsync(item.Id, null, null, null)).ReturnsAsync(item);
        var service = new ItemService(repository.Object, NullLogger<ItemService>.Instance, search.Object);

        await service.AddItemAsync(item);
        await service.DeleteItemAsync(item.Id);

        search.Verify(s => s.SyncAsync(item, It.IsAny<CancellationToken>()), Times.Once);
        search.Verify(s => s.RemoveAsync(item.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ItemSearchSync CreateSync(Mock<ISearchIndex> index) =>
        new(index.Object, new ItemSearchMapper(Site), Schemas, new ItemSearchOptions { SiteKey = Site }, NullLogger<ItemSearchSync>.Instance);
}
