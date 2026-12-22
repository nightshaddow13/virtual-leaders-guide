using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;
using VirtualLeadersGuide.Contracts;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Coverage for <c>/api/roundRobinBreaks</c> (P7-18, #247; VLG-1-7-19, #248; ADR-0085, ADR-0082): scoping, that a Break follows a Session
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


    // --- PATCH and DELETE (VLG-1-7-19, #248; ADR-0085's amendment) ---

    [Fact]
    public async Task ChangeTheGapLengthAndLabel_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 1, minutes: 20, label: "Water");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, saved.Id, afterSession: 3, minutes: 45, label: "  Lunch ");

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        await WithDbAsync(async db =>
        {
            RoundRobinBreak stored = await db.RoundRobinBreaks.AsNoTracking().SingleAsync();
            Assert.Equal((saved.Id, _event.Id, _roundRobin.Id, 3, 45, "Lunch"), (stored.Id, stored.EventId, stored.RoundRobinId, stored.AfterSession, stored.Minutes, stored.Label));
        });
    }

    [Fact]
    public async Task ClearTheLabel_WhenTheLabelIsBlank_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, label: "Snack");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, saved.Id, afterSession: 2, minutes: 30, label: "  ");

        Assert.True(response.IsSuccessStatusCode);
        await WithDbAsync(async db => Assert.Null((await db.RoundRobinBreaks.AsNoTracking().SingleAsync()).Label));
    }

    [Fact]
    public async Task KeepTheGap_WhenOnlyTheLengthChanges_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 30);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, saved.Id, afterSession: 2, minutes: 50);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        await WithDbAsync(async db => Assert.Equal(50, (await db.RoundRobinBreaks.AsNoTracking().SingleAsync()).Minutes));
    }

    [Fact]
    public async Task AcceptAMoveOntoTheGapAnotherBreakHasLeft_ForPatch()
    {
        RoundRobinBreak first = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 1);
        RoundRobinBreak second = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using HttpClient client = AdminClient();

        HttpResponseMessage movedAway = await PatchAsync(client, second.Id, afterSession: 3, minutes: 30);
        HttpResponseMessage movedOnto = await PatchAsync(client, first.Id, afterSession: 2, minutes: 30);

        Assert.True(movedAway.IsSuccessStatusCode);
        Assert.True(movedOnto.IsSuccessStatusCode);
    }

    [Fact]
    public async Task RejectWithConflictAndChangeNothing_WhenTheGapAlreadyHasABreak_ForPatch()
    {
        RoundRobinBreak mover = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 1, minutes: 20);
        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 30);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, mover.Id, afterSession: 2, minutes: 15);

        await AssertConflictAsync(response, "break-exists");
        await WithDbAsync(async db => Assert.Equal(
            [(1, 20), (2, 30)],
            (await db.RoundRobinBreaks.AsNoTracking().OrderBy(b => b.AfterSession).ToListAsync()).Select(b => (b.AfterSession, b.Minutes))));
    }

    [Theory]
    [InlineData(0, 30, "/data/attributes/afterSession")]
    [InlineData(4, 30, "/data/attributes/afterSession")]
    [InlineData(2, 4, "/data/attributes/minutes")]
    [InlineData(2, 121, "/data/attributes/minutes")]
    public async Task RejectWithUnprocessableEntity_WhenTheGapOrLengthIsOutOfRange_ForPatch(int afterSession, int minutes, string pointer)
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 30);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, saved.Id, afterSession, minutes);

        await AssertUnprocessableAsync(response, pointer);
        await WithDbAsync(async db => Assert.Equal((2, 30), (await db.RoundRobinBreaks.AsNoTracking().Select(b => new ValueTuple<int, int>(b.AfterSession, b.Minutes)).SingleAsync())));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheLabelIsTooLong_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, saved.Id, 2, 30, new string('x', RoundRobinBreakLimits.MaxLabelLength + 1));

        await AssertUnprocessableAsync(response, "/data/attributes/label");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheLongerBreakPushesTheLastSessionPastTheEvent_ForPatch()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddMinutes(200));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(bounded.Id, tab.Id);
        await _factory.CreateRoundRobinBreakAsync(bounded.Id, roundRobin.Id, afterSession: 1, minutes: 20);
        RoundRobinBreak other = await _factory.CreateRoundRobinBreakAsync(bounded.Id, roundRobin.Id, afterSession: 2, minutes: 10);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, other.Id, afterSession: 2, minutes: 40);

        await AssertUnprocessableAsync(response, "/data/attributes/minutes");
        await WithDbAsync(async db => Assert.Equal(10, (await db.RoundRobinBreaks.AsNoTracking().SingleAsync(b => b.Id == other.Id)).Minutes));
    }

    [Fact]
    public async Task RejectAnAttemptToMoveTheBreakToAnotherRoundRobin_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, (await _factory.CreateTabAsync(_event.Id)).Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"{Path}/{saved.Id}", new
        {
            data = new { type = "roundRobinBreaks", id = saved.Id, attributes = new { roundRobinId = other.Id } }
        });

        Assert.False(response.IsSuccessStatusCode);
        await WithDbAsync(async db => Assert.Equal(_roundRobin.Id, (await db.RoundRobinBreaks.AsNoTracking().SingleAsync()).RoundRobinId));
    }

    [Fact]
    public async Task Succeed_WhenAnAssignedDirectorPatches_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await PatchAsync(client, saved.Id, 2, 45);

        Assert.True(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task RejectWithForbiddenAndChangeNothing_WhenAnUnassignedDirectorPatches_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 30);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await PatchAsync(client, saved.Id, 2, 45);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.Equal(30, (await db.RoundRobinBreaks.AsNoTracking().SingleAsync()).Minutes));
    }

    [Fact]
    public async Task RejectWithForbidden_WhenABareUserPatches_ForPatch()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using HttpClient client = _factory.CreateUserClient(roleClaims: []);

        HttpResponseMessage response = await PatchAsync(client, saved.Id, 2, 45);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnswerConflict_WhenAConcurrentDirectorTakesTheGapFirst_ForPatch()
    {
        RoundRobinBreak mover = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 1, minutes: 20);
        RoundRobinBreak rival = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 3, minutes: 30);
        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            $"""
            CREATE TRIGGER concurrent_move BEFORE UPDATE ON RoundRobinBreaks
            WHEN NEW.Minutes = 15
            BEGIN
                UPDATE RoundRobinBreaks SET AfterSession = NEW.AfterSession WHERE Id = '{rival.Id.ToString().ToUpperInvariant()}';
            END
            """));
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, mover.Id, afterSession: 2, minutes: 15);

        await AssertConflictAsync(response, "break-exists");
    }

    [Fact]
    public async Task RemoveTheBreakAndFreeItsGap_ForDelete()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{saved.Id}");
        HttpResponseMessage added = await PostAsync(client, _roundRobin.Id, afterSession: 2, minutes: 15);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
    }

    [Fact]
    public async Task Succeed_WhenAnAssignedDirectorDeletes_ForDelete()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{saved.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbiddenAndKeepTheRow_WhenAnUnassignedDirectorDeletes_ForDelete()
    {
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"{Path}/{saved.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await WithDbAsync(async db => Assert.True(await db.RoundRobinBreaks.AnyAsync()));
    }

    [Fact]
    public async Task AnswerNotFoundToAnAdmin_AndForbiddenToADirector_WhenTheBreakIsMissing_ForDelete()
    {
        using HttpClient admin = AdminClient();
        using HttpClient director = DirectorClient(_event.Id);

        HttpResponseMessage asAdmin = await SendAsync(admin, HttpMethod.Delete, $"{Path}/{Guid.NewGuid()}");
        HttpResponseMessage asDirector = await SendAsync(director, HttpMethod.Delete, $"{Path}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, asAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asDirector.StatusCode);
    }

    [Fact]
    public async Task LetALongerTimingFit_OnceTheBreakIsShortenedOrRemoved_ForTheRoundRobinPatch()
    {
        Event bounded = await _factory.CreateEventAsync(startsAt: Morning, endsAt: Morning.AddMinutes(235));
        Tab tab = await _factory.CreateTabAsync(bounded.Id);
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(bounded.Id, tab.Id);
        RoundRobinBreak saved = await _factory.CreateRoundRobinBreakAsync(bounded.Id, roundRobin.Id, afterSession: 2, minutes: 60);
        using HttpClient client = AdminClient();

        HttpResponseMessage refused = await PatchRoundRobinAsync(client, roundRobin.Id, sessionMinutes: 42);
        HttpResponseMessage shortened = await PatchAsync(client, saved.Id, 2, 20);
        HttpResponseMessage fitsNow = await PatchRoundRobinAsync(client, roundRobin.Id, sessionMinutes: 42);

        await AssertUnprocessableAsync(refused, "/data/attributes/startsAt");
        Assert.True(shortened.IsSuccessStatusCode);
        Assert.True(fitsNow.IsSuccessStatusCode, await fitsNow.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> PatchAsync(
        HttpClient client, Guid id, int afterSession, int minutes, string? label = null) =>
        SendAsync(client, HttpMethod.Patch, $"{Path}/{id}", new
        {
            data = new { type = "roundRobinBreaks", id, attributes = new { afterSession, minutes, label } }
        });

    private static Task<HttpResponseMessage> PatchRoundRobinAsync(HttpClient client, Guid id, int sessionMinutes) =>
        SendAsync(client, HttpMethod.Patch, $"/api/roundRobins/{id}", new
        {
            data = new { type = "roundRobins", id, attributes = new { sessionMinutes } }
        });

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
