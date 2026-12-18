using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Coverage for <c>/api/roundRobins</c> (P7-6, #150; ADR-0083, ADR-0082): scoping, the create validation (ranges,
/// fit inside the Event's dates, the exact-screen rules) and that only Query and Post exist yet.
/// </remarks>
public class RoundRobinsResourceShould : IAsyncLifetime
{
    private const string JsonApiMediaType = "application/vnd.api+json";
    private const string Path = "/api/roundRobins";

    private static readonly DateTimeOffset Morning = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

    private ApiWebApplicationFactory _factory = null!;
    private Event _event = null!;
    private Tab _tab = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
        _event = await _factory.CreateEventAsync();
        _tab = await _factory.CreateTabAsync(_event.Id);
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task CreateTheRoundRobinWithTheEventOfItsTab_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, name = "  Saturday rotation ", startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db =>
        {
            RoundRobin stored = await db.RoundRobins.AsNoTracking().SingleAsync();
            Assert.Equal(_event.Id, stored.EventId);
            Assert.Equal(_tab.Id, stored.TabId);
            Assert.Null(stored.SubTabId);
            Assert.Equal("Saturday rotation", stored.Name);
            Assert.Equal(Morning, stored.StartsAt);
            Assert.Equal((40, 5, 4), (stored.SessionMinutes, stored.ChangeoverMinutes, stored.SessionCount));
        });
    }

    [Fact]
    public async Task StoreNoName_WhenTheNameIsBlank_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, name = "   ", startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db => Assert.Null((await db.RoundRobins.AsNoTracking().SingleAsync()).Name));
    }

    [Fact]
    public async Task StoreStartsAtInUtc_WhenGivenWithAnOffset_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = "2026-06-13T09:00:00-05:00" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db =>
        {
            RoundRobin stored = await db.RoundRobins.AsNoTracking().SingleAsync();
            Assert.Equal(new DateTimeOffset(2026, 6, 13, 14, 0, 0, TimeSpan.Zero), stored.StartsAt);
            Assert.Equal(TimeSpan.Zero, stored.StartsAt.Offset);
        });
    }

    [Fact]
    public async Task CreateOnASubTab_WhenTheSubTabIsUnderTheTab_ForPost()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, subTabId = subTab.Id, startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db => Assert.Equal(subTab.Id, (await db.RoundRobins.AsNoTracking().SingleAsync()).SubTabId));
    }

    [Fact]
    public async Task TreatTheBareTabAndItsSubTabAsSeparateScreens_ForPost()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, subTabId = subTab.Id, startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenNoTabIsSupplied_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { startsAt = Morning });

        await AssertUnprocessableAsync(response, "/data/attributes/tabId");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheSubTabIsNotUnderTheTab_ForPost()
    {
        Tab other = await _factory.CreateTabAsync(_event.Id);
        SubTab elsewhere = await _factory.CreateSubTabAsync(_event.Id, other.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, subTabId = elsewhere.Id, startsAt = Morning });

        await AssertUnprocessableAsync(response, "/data/attributes/subTabId");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenAnEventIdIsSupplied_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning, eventId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await WithDbAsync(async db => Assert.False(await db.RoundRobins.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenNoStartIsSupplied_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id });

        await AssertUnprocessableAsync(response, "/data/attributes/startsAt");
    }

    [Theory]
    [InlineData("sessionCount", 0)]
    [InlineData("sessionCount", 7)]
    [InlineData("sessionMinutes", 4)]
    [InlineData("sessionMinutes", 241)]
    [InlineData("changeoverMinutes", -1)]
    [InlineData("changeoverMinutes", 61)]
    public async Task RejectWithUnprocessableEntityAtThatAttribute_WhenANumberIsOutOfRange_ForPost(string attribute, int value)
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new Dictionary<string, object?>
        {
            ["tabId"] = _tab.Id, ["startsAt"] = Morning, [attribute] = value
        });

        await AssertUnprocessableAsync(response, $"/data/attributes/{attribute}");
        await WithDbAsync(async db => Assert.False(await db.RoundRobins.AnyAsync()));
    }

    [Theory]
    [InlineData("sessionCount", 1)]
    [InlineData("sessionCount", 6)]
    [InlineData("sessionMinutes", 5)]
    [InlineData("sessionMinutes", 240)]
    [InlineData("changeoverMinutes", 0)]
    [InlineData("changeoverMinutes", 60)]
    public async Task Succeed_WhenANumberSitsOnItsLimit_ForPost(string attribute, int value)
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new Dictionary<string, object?>
        {
            ["tabId"] = _tab.Id, ["startsAt"] = Morning, [attribute] = value
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheNameIsTooLong_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning, name = new string('x', 201) });

        await AssertUnprocessableAsync(response, "/data/attributes/name");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheLastSessionEndsAfterTheEvent_ForPost()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddHours(2));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        using HttpClient client = AdminClient();

        // 4 x 40 min + 3 x 5 min changeover = 175 min, past the 120 min the Event allows.
        HttpResponseMessage response = await PostAsync(client, new { tabId = tab.Id, startsAt = Morning });

        await AssertUnprocessableAsync(response, "/data/attributes/startsAt");
        await WithDbAsync(async db => Assert.False(await db.RoundRobins.AnyAsync()));
    }

    [Fact]
    public async Task Succeed_WhenTheLastSessionEndsExactlyWhenTheEventDoes_ForPost()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddMinutes(175));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = tab.Id, startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheFirstSessionStartsBeforeTheEvent_ForPost()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddDays(2));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = tab.Id, startsAt = Morning.AddMinutes(-1) });

        await AssertUnprocessableAsync(response, "/data/attributes/startsAt");
    }

    [Fact]
    public async Task OnlyCheckTheBoundTheEventHas_WhenItHasAStartButNoEnd_ForPost()
    {
        Event open = await _factory.CreateEventAsync(startsAt: Morning);
        Tab tab = await _factory.CreateTabAsync(open.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage late = await PostAsync(client, new { tabId = tab.Id, startsAt = Morning.AddDays(30) });
        Tab other = await _factory.CreateTabAsync(open.Id);
        HttpResponseMessage early = await PostAsync(client, new { tabId = other.Id, startsAt = Morning.AddMinutes(-1) });

        Assert.Equal(HttpStatusCode.Created, late.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, early.StatusCode);
    }

    [Fact]
    public async Task NotCheckFit_WhenTheEventHasNoDates_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning.AddYears(5) });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithSlotHasInfoPage_WhenAnInfoPageFillsThatScreen_ForPost()
    {
        InfoPage page = await _factory.CreateInfoPageAsync(_event.Id);
        await _factory.CreateInfoPagePlacementAsync(_event.Id, page.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning });

        await AssertConflictAsync(response, PlacementErrors.SlotHasInfoPage);
        await WithDbAsync(async db => Assert.False(await db.RoundRobins.AnyAsync()));
    }

    [Fact]
    public async Task Succeed_WhenAnInfoPageFillsOnlyTheBareTabAndTheRoundRobinIsOnASubTab_ForPost()
    {
        InfoPage page = await _factory.CreateInfoPageAsync(_event.Id);
        await _factory.CreateInfoPagePlacementAsync(_event.Id, page.Id, _tab.Id);
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, subTabId = subTab.Id, startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithRoundRobinExists_WhenTheScreenAlreadyHasOne_ForPost()
    {
        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning });

        await AssertConflictAsync(response, PlacementErrors.RoundRobinExists);
        await WithDbAsync(async db => Assert.Single(await db.RoundRobins.ToListAsync()));
    }

    [Fact]
    public async Task Succeed_WhenTheScreenHasActivities_ForPost()
    {
        Activity activity = await _factory.CreateActivityAsync(_event.Id);
        Section section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
        await _factory.CreateActivityPlacementAsync(_event.Id, activity.Id, _tab.Id, sectionId: section.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbiddenAndCreateNothing_WhenAnUnassignedDirectorCreates_ForPost()
    {
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.False(await db.RoundRobins.AnyAsync()));
    }

    [Fact]
    public async Task Succeed_WhenAnAssignedDirectorCreates_ForPost()
    {
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await PostAsync(client, new { tabId = _tab.Id, startsAt = Morning });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorNamesAMissingTab_ForPost()
    {
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PostAsync(client, new { tabId = Guid.NewGuid(), startsAt = Morning });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReturnOnlyTheAssignedEventsRoundRobins_WhenADirectorLists_ForGet()
    {
        Event other = await _factory.CreateEventAsync();
        Tab otherTab = await _factory.CreateTabAsync(other.Id);
        RoundRobin mine = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        await _factory.CreateRoundRobinAsync(other.Id, otherTab.Id);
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
        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(0, document.RootElement.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task ReturnTheTimingAttributes_WhenAnAssignedDirectorReadsOne_ForGetSingle()
    {
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, name: "Saturday");
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"{Path}/{roundRobin.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement attributes = document.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("Saturday", attributes.GetProperty("name").GetString());
        Assert.Equal(40, attributes.GetProperty("sessionMinutes").GetInt32());
        Assert.Equal(5, attributes.GetProperty("changeoverMinutes").GetInt32());
        Assert.Equal(4, attributes.GetProperty("sessionCount").GetInt32());
        Assert.Equal(_event.Id, attributes.GetProperty("eventId").GetGuid());
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorReadsOne_ForGetSingle()
    {
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"{Path}/{roundRobin.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task RejectAndKeepTheRow_WhenPatchingOrDeleting_UntilP77AndP78(string method)
    {
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, new HttpMethod(method), $"{Path}/{roundRobin.Id}",
            new { data = new { type = "roundRobins", id = roundRobin.Id.ToString(), attributes = new { sessionCount = 2 } } });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.Equal(4, (await db.RoundRobins.AsNoTracking().SingleAsync()).SessionCount));
    }

    private HttpClient AdminClient() =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.AdminRoleClaim()]);

    private HttpClient DirectorClient(Guid eventId) =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.DirectorRoleClaim(eventId)]);

    /// <summary>POSTs a Round Robin, filling in the dialog's defaults (4 x 40 min, 5 min changeover) for whatever <paramref name="values"/> leaves out.</summary>
    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object values)
    {
        Dictionary<string, object?> attributes = values is Dictionary<string, object?> given
            ? new Dictionary<string, object?>(given)
            : values.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(values));

        attributes.TryAdd("sessionMinutes", 40);
        attributes.TryAdd("changeoverMinutes", 5);
        attributes.TryAdd("sessionCount", 4);
        return SendAsync(client, HttpMethod.Post, Path, new { data = new { type = "roundRobins", attributes } });
    }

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
