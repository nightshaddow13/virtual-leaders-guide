using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;
using VirtualLeadersGuide.Contracts;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Coverage for <c>/api/roundRobinBreaks</c> (P7-18, #247; ADR-0085, ADR-0082): scoping, that a Break follows a Session
/// that has a next one, its ranges, that the rotation still fits inside the Event with the Break counted, and the
/// duplicate-gap rule. The lost-race scenario can't be provoked with one client, so a SQLite trigger plays the
/// concurrent Director who wins: just before the caller's insert it adds a Break after the same Session.
/// </remarks>
public class RoundRobinBreaksResourceShould : IAsyncLifetime
{
    private const string JsonApiMediaType = "application/vnd.api+json";
    private const string Path = "/api/roundRobinBreaks";

    private static readonly DateTimeOffset Morning = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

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
    public async Task CreateTheBreakWithTheEventOfItsRoundRobin_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, afterSession: 2, minutes: 30, label: "  Snack break ");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db =>
        {
            RoundRobinBreak stored = await db.RoundRobinBreaks.AsNoTracking().SingleAsync();
            Assert.Equal((_event.Id, _roundRobin.Id, 2, 30, "Snack break"), (stored.EventId, stored.RoundRobinId, stored.AfterSession, stored.Minutes, stored.Label));
        });
    }

    [Fact]
    public async Task StoreANullLabel_WhenTheLabelIsBlank_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, afterSession: 1, minutes: 15, label: "   ");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await WithDbAsync(async db => Assert.Null((await db.RoundRobinBreaks.AsNoTracking().SingleAsync()).Label));
    }

    [Fact]
    public async Task AcceptALabelOfExactlyTheMaximumLength_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 1, 15, new string('x', RoundRobinBreakLimits.MaxLabelLength));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task AcceptABreakShorterThanTheChangeover_ForPost()
    {
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, (await _factory.CreateTabAsync(_event.Id)).Id, changeoverMinutes: 10);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, roundRobin.Id, afterSession: 1, minutes: 5);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Succeed_WhenAnAssignedDirectorPosts_ForPost()
    {
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, 30);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbiddenAndCreateNothing_WhenAnUnassignedDirectorPosts_ForPost()
    {
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, 30);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.False(await db.RoundRobinBreaks.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithForbidden_WhenABareUserPosts_ForPost()
    {
        using HttpClient client = _factory.CreateUserClient(roleClaims: []);

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, 30);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenADirectorNamesAMissingRoundRobin_ForPost()
    {
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await PostAsync(client, Guid.NewGuid(), 2, 30);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenAnAdminNamesAMissingRoundRobin_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, Guid.NewGuid(), 2, 30);

        await AssertUnprocessableAsync(response, "/data/attributes/roundRobinId");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task RejectWithUnprocessableEntity_WhenNoSessionFollowsTheGap_ForPost(int afterSession)
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, afterSession, 30);

        await AssertUnprocessableAsync(response, "/data/attributes/afterSession");
        await WithDbAsync(async db => Assert.False(await db.RoundRobinBreaks.AnyAsync()));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheRoundRobinHasOneSession_ForPost()
    {
        RoundRobin single = await _factory.CreateRoundRobinAsync(_event.Id, (await _factory.CreateTabAsync(_event.Id)).Id, sessionCount: 1);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, single.Id, 1, 30);

        await AssertUnprocessableAsync(response, "/data/attributes/afterSession");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(121)]
    [InlineData(0)]
    public async Task RejectWithUnprocessableEntity_WhenTheLengthIsOutOfRange_ForPost(int minutes)
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, minutes);

        await AssertUnprocessableAsync(response, "/data/attributes/minutes");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(120)]
    public async Task AcceptTheLimits_WhenTheLengthIsExactlyAtThem_ForPost(int minutes)
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, minutes);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheLabelIsTooLong_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, 30, new string('x', RoundRobinBreakLimits.MaxLabelLength + 1));

        await AssertUnprocessableAsync(response, "/data/attributes/label");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheBreakPushesTheLastSessionPastTheEvent_ForPost()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddMinutes(175));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(bounded.Id, tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, roundRobin.Id, afterSession: 2, minutes: 30);

        await AssertUnprocessableAsync(response, "/data/attributes/minutes");
        await WithDbAsync(async db => Assert.False(await db.RoundRobinBreaks.AnyAsync()));
    }

    [Fact]
    public async Task Succeed_WhenTheBreakLeavesTheLastSessionEndingExactlyWhenTheEventDoes_ForPost()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddMinutes(175));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(bounded.Id, tab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, roundRobin.Id, afterSession: 2, minutes: 5);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task CountTheBreaksAlreadyStored_WhenCheckingTheFit_ForPost()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddMinutes(200));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(bounded.Id, tab.Id);
        await _factory.CreateRoundRobinBreakAsync(bounded.Id, roundRobin.Id, afterSession: 1, minutes: 20);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, roundRobin.Id, afterSession: 2, minutes: 20);

        await AssertUnprocessableAsync(response, "/data/attributes/minutes");
    }

    [Fact]
    public async Task RejectWithConflictAndKeepTheRow_WhenTheGapAlreadyHasABreak_ForPost()
    {
        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 30);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, 15);

        await AssertConflictAsync(response, "break-exists");
        await WithDbAsync(async db => Assert.Equal(30, (await db.RoundRobinBreaks.AsNoTracking().SingleAsync()).Minutes));
    }

    [Fact]
    public async Task AllowTheSameGapOnAnotherRoundRobin_ForPost()
    {
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, (await _factory.CreateTabAsync(_event.Id)).Id);
        await _factory.CreateRoundRobinBreakAsync(_event.Id, other.Id, afterSession: 2);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, 30);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task AnswerConflict_WhenAConcurrentDirectorTakesTheGapFirst_ForPost()
    {
        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            $"""
            CREATE TRIGGER concurrent_add BEFORE INSERT ON RoundRobinBreaks
            WHEN NEW.Minutes = 15
            BEGIN
                INSERT INTO RoundRobinBreaks (Id, EventId, RoundRobinId, AfterSession, Minutes, Label)
                VALUES ('{Guid.NewGuid().ToString().ToUpperInvariant()}', NEW.EventId, NEW.RoundRobinId, NEW.AfterSession, 30, NULL);
            END
            """));
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, _roundRobin.Id, 2, 15);

        await AssertConflictAsync(response, "break-exists");
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorReadsOne_ForGet()
    {
        RoundRobinBreak stored = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, 2);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"{Path}/{stored.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReturnOnlyTheAssignedEventsBreaks_ForGet()
    {
        Event other = await _factory.CreateEventAsync();
        Tab otherTab = await _factory.CreateTabAsync(other.Id);
        RoundRobin otherRoundRobin = await _factory.CreateRoundRobinAsync(other.Id, otherTab.Id);
        RoundRobinBreak mine = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, 2);
        await _factory.CreateRoundRobinBreakAsync(other.Id, otherRoundRobin.Id, 2);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal([mine.Id.ToString()], document.RootElement.GetProperty("data").EnumerateArray().Select(row => row.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task FilterByRoundRobinAndSortByAfterSession_ForGet()
    {
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, (await _factory.CreateTabAsync(_event.Id)).Id);
        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 3);
        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 1);
        await _factory.CreateRoundRobinBreakAsync(_event.Id, other.Id, afterSession: 2);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"{Path}?filter=equals(roundRobinId,'{_roundRobin.Id}')&sort=afterSession");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            [1, 3],
            document.RootElement.GetProperty("data").EnumerateArray()
                .Select(row => row.GetProperty("attributes").GetProperty("afterSession").GetInt32()));
    }

    private HttpClient AdminClient() =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.AdminRoleClaim()]);

    private HttpClient DirectorClient(Guid eventId) =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.DirectorRoleClaim(eventId)]);

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, Guid roundRobinId, int afterSession, int minutes, string? label = null) =>
        SendAsync(client, HttpMethod.Post, Path, new
        {
            data = new { type = "roundRobinBreaks", attributes = new { roundRobinId, afterSession, minutes, label } }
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
