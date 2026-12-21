using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Coverage for <c>/api/roundRobinStations</c> (P7-9, #153; ADR-0061, ADR-0082): scoping, that only a Section on the
/// Round Robin's own screen can be a Station, the duplicate rule, the server-assigned <c>SortOrder</c>, and that
/// there is no Patch. The lost-race scenario can't be provoked with one client, so a SQLite trigger plays the
/// concurrent Director who wins: just before the caller's insert it adds a Station with the same <c>SortOrder</c>, so
/// the insert fails on the unique index after the definition's pre-checks have passed.
/// </remarks>
public class RoundRobinStationsResourceShould : IAsyncLifetime
{
    private const string JsonApiMediaType = "application/vnd.api+json";
    private const string Path = "/api/roundRobinStations";

    private ApiWebApplicationFactory _factory = null!;
    private Event _event = null!;
    private Tab _tab = null!;
    private RoundRobin _roundRobin = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
        _event = await _factory.CreateEventAsync();
        _tab = await _factory.CreateTabAsync(_event.Id);
        _roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task CreateTheStationWithTheEventOfItsRoundRobinAndTheNextSortOrder_ForPost()
    {
        Section first = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Canoeing");
        Section second = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Field Games");
        using HttpClient client = AdminClient();

        HttpResponseMessage one = await PostAsync(client, _roundRobin.Id, first.Id);
        HttpResponseMessage two = await PostAsync(client, _roundRobin.Id, second.Id);

        Assert.Equal(HttpStatusCode.Created, one.StatusCode);
        Assert.Equal(HttpStatusCode.Created, two.StatusCode);
        await WithDbAsync(async db =>
        {
            List<RoundRobinStation> stored = await db.RoundRobinStations.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
            Assert.Equal([first.Id, second.Id], stored.Select(s => s.SectionId));
            Assert.Equal([0, 1], stored.Select(s => s.SortOrder));
            Assert.All(stored, s => Assert.Equal((_event.Id, _roundRobin.Id), (s.EventId, s.RoundRobinId)));
        });
    }

    [Fact]
    public async Task AssignOneMoreThanTheHighestSortOrder_WhenARemovalLeftAGap_ForPost()
    {
        Section kept = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Canoeing");
        Section added = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Field Games");
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, kept.Id, sortOrder: 4);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, added.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db =>
            Assert.Equal(5, (await db.RoundRobinStations.AsNoTracking().SingleAsync(s => s.SectionId == added.Id)).SortOrder));
    }

    [Fact]
    public async Task CreateOnASubTab_WhenTheSectionIsUnderThatSubTab_ForPost()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        RoundRobin onSubTab = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);
        Section section = await _factory.CreateSectionUnderSubTabAsync(_event.Id, subTab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, onSubTab.Id, section.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheSectionIsOnAnotherTab_ForPost()
    {
        Tab other = await _factory.CreateTabAsync(_event.Id);
        Section elsewhere = await _factory.CreateSectionUnderTabAsync(_event.Id, other.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, elsewhere.Id);

        await AssertUnprocessableAsync(response, "/data/attributes/sectionId");
        await WithDbAsync(async db => Assert.False(await db.RoundRobinStations.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheRoundRobinIsOnASubTabAndTheSectionIsOnTheBareTab_ForPost()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        RoundRobin onSubTab = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);
        Section onBareTab = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, onSubTab.Id, onBareTab.Id);

        await AssertUnprocessableAsync(response, "/data/attributes/sectionId");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheRoundRobinIsOnTheBareTabAndTheSectionIsOnASubTab_ForPost()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        Section onSubTab = await _factory.CreateSectionUnderSubTabAsync(_event.Id, subTab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, onSubTab.Id);

        await AssertUnprocessableAsync(response, "/data/attributes/sectionId");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheSectionDoesNotExist_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, Guid.NewGuid());

        await AssertUnprocessableAsync(response, "/data/attributes/sectionId");
    }

    [Theory]
    [InlineData("eventId")]
    [InlineData("sortOrder")]
    public async Task RejectWithUnprocessableEntity_WhenAServerAssignedAttributeIsSupplied_ForPost(string attribute)
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();
        object value = attribute == "eventId" ? Guid.NewGuid() : 7;

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, Path, new
        {
            data = new
            {
                type = "roundRobinStations",
                attributes = new Dictionary<string, object> { ["roundRobinId"] = _roundRobin.Id, ["sectionId"] = section.Id, [attribute] = value }
            }
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await WithDbAsync(async db => Assert.False(await db.RoundRobinStations.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithStationDuplicate_WhenTheSectionIsAlreadyAStation_ForPost()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, section.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, section.Id);

        await AssertConflictAsync(response, PlacementErrors.StationDuplicate);
        await WithDbAsync(async db => Assert.Equal(1, await db.RoundRobinStations.CountAsync()));
    }

    [Fact]
    public async Task RejectWithStationDuplicateAndKeepNothing_WhenAConcurrentAddTookTheSortOrder_ForPost()
    {
        Section mine = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Canoeing");
        Section winners = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Field Games");
        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync($"""
            CREATE TRIGGER concurrent_add BEFORE INSERT ON RoundRobinStations
            WHEN NEW.SectionId = '{mine.Id.ToString().ToUpperInvariant()}'
            BEGIN
                INSERT INTO RoundRobinStations (Id, EventId, RoundRobinId, SectionId, SortOrder)
                VALUES ('{Guid.NewGuid().ToString().ToUpperInvariant()}', '{_event.Id.ToString().ToUpperInvariant()}',
                        '{_roundRobin.Id.ToString().ToUpperInvariant()}', '{winners.Id.ToString().ToUpperInvariant()}', NEW.SortOrder);
            END
            """));
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, mine.Id);

        await AssertConflictAsync(response, PlacementErrors.StationDuplicate);
        await WithDbAsync(async db => Assert.Equal(0, await db.RoundRobinStations.CountAsync()));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenAnAdminNamesAMissingRoundRobin_ForPost()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, Guid.NewGuid(), section.Id);

        await AssertUnprocessableAsync(response, "/data/attributes/roundRobinId");
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorNamesAMissingRoundRobin_ForPost()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PostAsync(client, Guid.NewGuid(), section.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbiddenAndCreateNothing_WhenAnUnassignedDirectorCreates_ForPost()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, section.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.False(await db.RoundRobinStations.AnyAsync()));
    }

    [Fact]
    public async Task Succeed_WhenAnAssignedDirectorCreates_ForPost()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, section.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task ReturnOnlyTheAssignedEventsStations_WhenADirectorLists_ForGet()
    {
        Section mineSection = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        RoundRobinStation mine = await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, mineSection.Id);
        Event other = await _factory.CreateEventAsync();
        Tab otherTab = await _factory.CreateTabAsync(other.Id);
        RoundRobin otherRoundRobin = await _factory.CreateRoundRobinAsync(other.Id, otherTab.Id);
        Section otherSection = await _factory.CreateSectionUnderTabAsync(other.Id, otherTab.Id);
        await _factory.CreateRoundRobinStationAsync(other.Id, otherRoundRobin.Id, otherSection.Id);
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
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, section.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(0, document.RootElement.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorReadsOne_ForGetSingle()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        RoundRobinStation station = await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, section.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"{Path}/{station.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task FilterByRoundRobinAndSortBySortOrder_ForGet()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);
        Section a = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "A");
        Section b = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "B");
        Section c = await _factory.CreateSectionUnderSubTabAsync(_event.Id, subTab.Id, "C");
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, a.Id, sortOrder: 3);
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, b.Id, sortOrder: 1);
        await _factory.CreateRoundRobinStationAsync(_event.Id, other.Id, c.Id, sortOrder: 0);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"{Path}?filter=equals(roundRobinId,'{_roundRobin.Id}')&sort=sortOrder");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            [b.Id, a.Id],
            document.RootElement.GetProperty("data").EnumerateArray()
                .Select(row => row.GetProperty("attributes").GetProperty("sectionId").GetGuid()));
    }

    [Fact]
    public async Task RemoveTheRow_WhenAnAssignedDirectorDeletes_ForDelete()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        RoundRobinStation station = await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, section.Id);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{station.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await WithDbAsync(async db =>
        {
            Assert.False(await db.RoundRobinStations.AnyAsync());
            Assert.True(await db.Sections.AnyAsync(s => s.Id == section.Id));
        });
    }

    [Fact]
    public async Task RejectWithForbiddenAndKeepTheRow_WhenAnUnassignedDirectorDeletes_ForDelete()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        RoundRobinStation station = await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, section.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{station.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.True(await db.RoundRobinStations.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithNotFound_WhenAnAdminDeletesAMissingStation_ForDelete()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RefuseAndKeepTheRow_WhenPatching_BecauseStationsAreNeverReordered()
    {
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        RoundRobinStation station = await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, section.Id, sortOrder: 2);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"{Path}/{station.Id}", new
        {
            data = new { type = "roundRobinStations", id = station.Id.ToString(), attributes = new { sortOrder = 0 } }
        });

        Assert.False(response.IsSuccessStatusCode);
        await WithDbAsync(async db => Assert.Equal(2, (await db.RoundRobinStations.AsNoTracking().SingleAsync()).SortOrder));
    }

    private HttpClient AdminClient() =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.AdminRoleClaim()]);

    private HttpClient DirectorClient(Guid eventId) =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.DirectorRoleClaim(eventId)]);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid roundRobinId, Guid sectionId) =>
        SendAsync(client, HttpMethod.Post, Path, new
        {
            data = new { type = "roundRobinStations", attributes = new { roundRobinId, sectionId } }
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
