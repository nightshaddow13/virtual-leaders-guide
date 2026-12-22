using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Coverage for <c>/api/roundRobinGroups</c> (P7-10, #154; ADR-0082): scoping, that only a Group of the Round Robin's
/// own Event can take part, the duplicate rule, the server-assigned <c>SortOrder</c>, and that there is no Patch. The
/// lost-race scenario can't be provoked with one client, so a SQLite trigger plays the concurrent Director who wins:
/// just before the caller's insert it adds a row with the same <c>SortOrder</c>, so the insert fails on the unique index
/// after the definition's pre-checks have passed.
/// </remarks>
public class RoundRobinGroupsResourceShould : IAsyncLifetime
{
    private const string JsonApiMediaType = "application/vnd.api+json";
    private const string Path = "/api/roundRobinGroups";

    private ApiWebApplicationFactory _factory = null!;
    private Event _event = null!;
    private RoundRobin _roundRobin = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
        _event = await _factory.CreateEventAsync();
        Tab tab = await _factory.CreateTabAsync(_event.Id);
        _roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, tab.Id);
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task CreateTheRowWithTheEventOfItsRoundRobinAndTheNextSortOrder_ForPost()
    {
        Group first = await _factory.CreateGroupAsync(_event.Id, "Den 1", 0);
        Group second = await _factory.CreateGroupAsync(_event.Id, "Den 2", 1);
        using HttpClient client = AdminClient();

        HttpResponseMessage one = await PostAsync(client, _roundRobin.Id, first.Id);
        HttpResponseMessage two = await PostAsync(client, _roundRobin.Id, second.Id);

        Assert.Equal(HttpStatusCode.Created, one.StatusCode);
        Assert.Equal(HttpStatusCode.Created, two.StatusCode);
        await WithDbAsync(async db =>
        {
            List<RoundRobinGroup> stored = await db.RoundRobinGroups.AsNoTracking().OrderBy(g => g.SortOrder).ToListAsync();
            Assert.Equal([first.Id, second.Id], stored.Select(g => g.GroupId));
            Assert.Equal([0, 1], stored.Select(g => g.SortOrder));
            Assert.All(stored, g => Assert.Equal((_event.Id, _roundRobin.Id), (g.EventId, g.RoundRobinId)));
        });
    }

    [Fact]
    public async Task AssignOneMoreThanTheHighestSortOrder_WhenARemovalLeftAGap_ForPost()
    {
        Group kept = await _factory.CreateGroupAsync(_event.Id, "Den 1", 0);
        Group added = await _factory.CreateGroupAsync(_event.Id, "Den 2", 1);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, kept.Id, sortOrder: 4);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, added.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db =>
            Assert.Equal(5, (await db.RoundRobinGroups.AsNoTracking().SingleAsync(g => g.GroupId == added.Id)).SortOrder));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheGroupIsOnAnotherEvent_ForPost()
    {
        Event other = await _factory.CreateEventAsync();
        Group elsewhere = await _factory.CreateGroupAsync(other.Id, "Den 1");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, elsewhere.Id);

        await AssertUnprocessableAsync(response, "/data/attributes/groupId");
        await WithDbAsync(async db => Assert.False(await db.RoundRobinGroups.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheGroupDoesNotExist_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, Guid.NewGuid());

        await AssertUnprocessableAsync(response, "/data/attributes/groupId");
    }

    [Theory]
    [InlineData("eventId")]
    [InlineData("sortOrder")]
    public async Task RejectWithUnprocessableEntity_WhenAServerAssignedAttributeIsSupplied_ForPost(string attribute)
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        using HttpClient client = AdminClient();
        object value = attribute == "eventId" ? Guid.NewGuid() : 7;

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, Path, new
        {
            data = new
            {
                type = "roundRobinGroups",
                attributes = new Dictionary<string, object> { ["roundRobinId"] = _roundRobin.Id, ["groupId"] = group.Id, [attribute] = value }
            }
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await WithDbAsync(async db => Assert.False(await db.RoundRobinGroups.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithRoundRobinGroupDuplicate_WhenTheGroupAlreadyTakesPart_ForPost()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, group.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, group.Id);

        await AssertConflictAsync(response, PlacementErrors.RoundRobinGroupDuplicate);
        await WithDbAsync(async db => Assert.Equal(1, await db.RoundRobinGroups.CountAsync()));
    }

    [Fact]
    public async Task RejectWithRoundRobinGroupDuplicateAndKeepNothing_WhenAConcurrentAddTookTheSortOrder_ForPost()
    {
        Group mine = await _factory.CreateGroupAsync(_event.Id, "Den 1", 0);
        Group winners = await _factory.CreateGroupAsync(_event.Id, "Den 2", 1);
        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync($"""
            CREATE TRIGGER concurrent_add BEFORE INSERT ON RoundRobinGroups
            WHEN NEW.GroupId = '{mine.Id.ToString().ToUpperInvariant()}'
            BEGIN
                INSERT INTO RoundRobinGroups (Id, EventId, RoundRobinId, GroupId, SortOrder)
                VALUES ('{Guid.NewGuid().ToString().ToUpperInvariant()}', '{_event.Id.ToString().ToUpperInvariant()}',
                        '{_roundRobin.Id.ToString().ToUpperInvariant()}', '{winners.Id.ToString().ToUpperInvariant()}', NEW.SortOrder);
            END
            """));
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, mine.Id);

        await AssertConflictAsync(response, PlacementErrors.RoundRobinGroupDuplicate);
        await WithDbAsync(async db => Assert.Equal(0, await db.RoundRobinGroups.CountAsync()));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenAnAdminNamesAMissingRoundRobin_ForPost()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, Guid.NewGuid(), group.Id);

        await AssertUnprocessableAsync(response, "/data/attributes/roundRobinId");
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorNamesAMissingRoundRobin_ForPost()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PostAsync(client, Guid.NewGuid(), group.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbiddenAndCreateNothing_WhenAnUnassignedDirectorCreates_ForPost()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, group.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.False(await db.RoundRobinGroups.AnyAsync()));
    }

    [Fact]
    public async Task Succeed_WhenAnAssignedDirectorCreates_ForPost()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, group.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task ReturnOnlyTheAssignedEventsRows_WhenADirectorLists_ForGet()
    {
        Group mineGroup = await _factory.CreateGroupAsync(_event.Id);
        RoundRobinGroup mine = await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, mineGroup.Id);
        Event other = await _factory.CreateEventAsync();
        Tab otherTab = await _factory.CreateTabAsync(other.Id);
        RoundRobin otherRoundRobin = await _factory.CreateRoundRobinAsync(other.Id, otherTab.Id);
        Group otherGroup = await _factory.CreateGroupAsync(other.Id);
        await _factory.CreateRoundRobinGroupAsync(other.Id, otherRoundRobin.Id, otherGroup.Id);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement data = document.RootElement.GetProperty("data");
        Assert.Equal(1, data.GetArrayLength());
        Assert.Equal(mine.Id.ToString(), data[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task ReturnNothing_WhenAnUnassignedDirectorLists_ForGet()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, group.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(0, document.RootElement.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorReadsOne_ForGetSingle()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        RoundRobinGroup row = await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, group.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"{Path}/{row.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task FilterByRoundRobinAndSortBySortOrder_ForGet()
    {
        Tab otherTab = await _factory.CreateTabAsync(_event.Id);
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, otherTab.Id);
        Group a = await _factory.CreateGroupAsync(_event.Id, "A", 0);
        Group b = await _factory.CreateGroupAsync(_event.Id, "B", 1);
        Group c = await _factory.CreateGroupAsync(_event.Id, "C", 2);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, a.Id, sortOrder: 3);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, b.Id, sortOrder: 1);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, other.Id, c.Id, sortOrder: 0);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"{Path}?filter=equals(roundRobinId,'{_roundRobin.Id}')&sort=sortOrder");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            [b.Id, a.Id],
            document.RootElement.GetProperty("data").EnumerateArray()
                .Select(row => row.GetProperty("attributes").GetProperty("groupId").GetGuid()));
    }

    [Fact]
    public async Task RemoveTheRow_WhenAnAssignedDirectorDeletes_ForDelete()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        RoundRobinGroup row = await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, group.Id);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{row.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await WithDbAsync(async db =>
        {
            Assert.False(await db.RoundRobinGroups.AnyAsync());
            Assert.True(await db.Groups.AnyAsync(g => g.Id == group.Id));
        });
    }

    [Fact]
    public async Task RejectWithForbiddenAndKeepTheRow_WhenAnUnassignedDirectorDeletes_ForDelete()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        RoundRobinGroup row = await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, group.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{row.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.True(await db.RoundRobinGroups.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithNotFound_WhenAnAdminDeletesAMissingRow_ForDelete()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RefuseAndKeepTheRow_WhenPatching_BecauseGroupsAreNeverReordered()
    {
        Group group = await _factory.CreateGroupAsync(_event.Id);
        RoundRobinGroup row = await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, group.Id, sortOrder: 2);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"{Path}/{row.Id}", new
        {
            data = new { type = "roundRobinGroups", id = row.Id.ToString(), attributes = new { sortOrder = 0 } }
        });

        Assert.False(response.IsSuccessStatusCode);
        await WithDbAsync(async db => Assert.Equal(2, (await db.RoundRobinGroups.AsNoTracking().SingleAsync()).SortOrder));
    }

    private HttpClient AdminClient() =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.AdminRoleClaim()]);

    private HttpClient DirectorClient(Guid eventId) =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.DirectorRoleClaim(eventId)]);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid roundRobinId, Guid groupId) =>
        SendAsync(client, HttpMethod.Post, Path, new
        {
            data = new { type = "roundRobinGroups", attributes = new { roundRobinId, groupId } }
        });

    private async Task WithDbAsync(Func<VirtualLeadersGuideDbContext, Task> assert)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        await assert(scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>());
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string expectedCode)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedCode, document.RootElement.GetProperty("errors")[0].GetProperty("code").GetString());
    }

    private static async Task AssertUnprocessableAsync(HttpResponseMessage response, string expectedPointer)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            expectedPointer,
            document.RootElement.GetProperty("errors")[0].GetProperty("source").GetProperty("pointer").GetString());
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string requestUri, object? body = null)
    {
        using var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));

        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        }

        return await client.SendAsync(request);
    }
}
