using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

public class ApiRoundRobinClientShould
{
    private const string JsonApiMediaType = "application/vnd.api+json";
    private static readonly DateTimeOffset Nine = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

    private static ApiRoundRobinClient CreateClient(HttpMessageHandler handler) => ApiClientTestFactory.CreateRoundRobinClient(handler);

    private static object Resource(Guid id, object attributes) => new { type = "roundRobins", id = id.ToString(), attributes };

    private static HttpResponseMessage JsonApiResponse<T>(HttpStatusCode status, T body)
    {
        var response = new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        return response;
    }

    private static HttpResponseMessage Conflict(string code) =>
        JsonApiResponse(HttpStatusCode.Conflict, new { errors = new[] { new { status = "409", code, title = "Resource conflict." } } });

    private static Task<(RoundRobinWriteOutcome Outcome, RoundRobinDto? RoundRobin, IReadOnlyList<FormError> Errors)> Create(
        ApiRoundRobinClient client, Guid? tabId = null, Guid? subTabId = null, string? name = null) =>
        client.CreateAsync(tabId ?? Guid.NewGuid(), subTabId, name, Nine, 40, 5, 4, CancellationToken.None);

    [Fact]
    public async Task SendTheTimingAndTheScreenButNoEventId_WhenCreating_ForCreateAsync()
    {
        Guid tabId = Guid.NewGuid(), subTabId = Guid.NewGuid();
        string? sentBody = null;
        string? sentMethod = null;
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            sentMethod = request.Method.Method;
            sentPath = request.RequestUri!.AbsolutePath;
            return JsonApiResponse(HttpStatusCode.Created, new
            {
                data = Resource(Guid.NewGuid(), new { eventId = Guid.NewGuid(), tabId, subTabId, name = "Saturday", startsAt = Nine, sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 })
            });
        });

        (RoundRobinWriteOutcome outcome, RoundRobinDto? created, _) = await Create(CreateClient(handler), tabId, subTabId, "  Saturday ");

        Assert.Equal(RoundRobinWriteOutcome.Success, outcome);
        Assert.Equal(("POST", "/api/roundRobins"), (sentMethod, sentPath));
        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement data = body.RootElement.GetProperty("data");
        Assert.Equal("roundRobins", data.GetProperty("type").GetString());
        JsonElement attributes = data.GetProperty("attributes");
        Assert.Equal(tabId, attributes.GetProperty("tabId").GetGuid());
        Assert.Equal(subTabId, attributes.GetProperty("subTabId").GetGuid());
        Assert.Equal("Saturday", attributes.GetProperty("name").GetString());
        Assert.Equal(Nine, attributes.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal((40, 5, 4), (attributes.GetProperty("sessionMinutes").GetInt32(), attributes.GetProperty("changeoverMinutes").GetInt32(), attributes.GetProperty("sessionCount").GetInt32()));
        Assert.False(attributes.TryGetProperty("eventId", out _));
        Assert.Equal(("Saturday", subTabId), (created!.Name, created.SubTabId));
    }

    [Fact]
    public async Task OmitTheNameAndSubTab_WhenTheyAreBlank_ForCreateAsync()
    {
        string? sentBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            return JsonApiResponse(HttpStatusCode.Created, new
            {
                data = Resource(Guid.NewGuid(), new { tabId = Guid.NewGuid(), startsAt = Nine, sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 })
            });
        });

        (_, RoundRobinDto? created, _) = await Create(CreateClient(handler), name: "   ");

        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement attributes = body.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.False(attributes.TryGetProperty("name", out _));
        Assert.False(attributes.TryGetProperty("subTabId", out _));
        Assert.Equal("Rotation", created!.Title);
    }

    [Fact]
    public async Task ReturnForbidden_WhenApiRefusesTheCaller_ForCreateAsync()
    {
        (RoundRobinWriteOutcome outcome, _, _) = await Create(CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden)));

        Assert.Equal(RoundRobinWriteOutcome.Forbidden, outcome);
    }

    [Fact]
    public async Task ReturnInvalidWithTheApisMessagePerField_WhenApiRefusesAValue_ForCreateAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new object[]
            {
                new { status = "422", title = "Runs past the Event.", detail = "4 sessions would end after the Event ends.", source = new { pointer = "/data/attributes/startsAt" } },
                new { status = "422", title = "Too short.", detail = (string?)null, source = new { pointer = "/data/attributes/sessionMinutes" } }
            }
        });

        (RoundRobinWriteOutcome outcome, RoundRobinDto? created, IReadOnlyList<FormError> errors) = await Create(CreateClient(handler));

        Assert.Equal(RoundRobinWriteOutcome.Invalid, outcome);
        Assert.Null(created);
        Assert.Equal(
            [new FormError("startsAt", "4 sessions would end after the Event ends."), new FormError("sessionMinutes", "Too short.")],
            errors);
    }

    [Theory]
    [InlineData("slot-has-infopage", RoundRobinWriteOutcome.SlotHasInfoPage)]
    [InlineData("round-robin-exists", RoundRobinWriteOutcome.AlreadyExists)]
    public async Task MapTheConflictCode_ForCreateAsync(string code, RoundRobinWriteOutcome expected)
    {
        (RoundRobinWriteOutcome outcome, _, _) = await Create(CreateClient(new StubHttpMessageHandler(_ => Conflict(code))));

        Assert.Equal(expected, outcome);
    }

    [Fact]
    public async Task ThrowRoundRobinDataUnavailableException_WhenAConflictCarriesAnUnknownCode_ForCreateAsync()
    {
        ApiRoundRobinClient client = CreateClient(new StubHttpMessageHandler(_ => Conflict("something-new")));

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(() => Create(client));
    }

    [Fact]
    public async Task ThrowRoundRobinDataUnavailableException_WhenApiFails_ForCreateAsync()
    {
        ApiRoundRobinClient client = CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(() => Create(client));
    }

    [Fact]
    public async Task ThrowRoundRobinDataUnavailableException_WhenApiIsUnreachable_ForCreateAsync()
    {
        ApiRoundRobinClient client = CreateClient(StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")));

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(() => Create(client));
    }

    [Fact]
    public async Task ReturnTheRoundRobin_WhenApiRespondsWithOk_ForGetAsync()
    {
        Guid id = Guid.NewGuid(), tabId = Guid.NewGuid();
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new
        {
            data = Resource(id, new { eventId = Guid.NewGuid(), tabId, startsAt = Nine, sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 })
        });

        (RoundRobinReadOutcome outcome, RoundRobinDto? roundRobin) = await CreateClient(handler).GetAsync(id, CancellationToken.None);

        Assert.Equal(RoundRobinReadOutcome.Success, outcome);
        Assert.Equal((id, tabId, Nine), (roundRobin!.Id, roundRobin.TabId, roundRobin.StartsAt));
        Assert.Null(roundRobin.SubTabId);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, RoundRobinReadOutcome.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, RoundRobinReadOutcome.NotFound)]
    public async Task MapTheStatus_ForGetAsync(HttpStatusCode status, RoundRobinReadOutcome expected)
    {
        (RoundRobinReadOutcome outcome, RoundRobinDto? roundRobin) =
            await CreateClient(StubHttpMessageHandler.RespondingWith(status)).GetAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Null(roundRobin);
    }

    [Fact]
    public async Task ThrowRoundRobinDataUnavailableException_WhenApiFails_ForGetAsync()
    {
        ApiRoundRobinClient client = CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(() => client.GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    private static Task<(RoundRobinWriteOutcome Outcome, RoundRobinDto? RoundRobin, IReadOnlyList<FormError> Errors)> Update(
        ApiRoundRobinClient client, Guid id, string? name = null) =>
        client.UpdateAsync(id, name, Nine.AddHours(1), 30, 10, 3, CancellationToken.None);

    private static object Stored(Guid id, Guid tabId, string? name = "Saturday") =>
        Resource(id, new { eventId = Guid.NewGuid(), tabId, name, startsAt = Nine.AddHours(1), sessionMinutes = 30, changeoverMinutes = 10, sessionCount = 3 });

    [Fact]
    public async Task PatchTheTimingAndNameButNeverTheScreen_ForUpdateAsync()
    {
        Guid id = Guid.NewGuid(), tabId = Guid.NewGuid();
        string? sentBody = null;
        string? sentMethod = null;
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            sentMethod = request.Method.Method;
            sentPath = request.RequestUri!.AbsolutePath;
            return JsonApiResponse(HttpStatusCode.OK, new { data = Stored(id, tabId) });
        });

        (RoundRobinWriteOutcome outcome, RoundRobinDto? saved, _) = await Update(CreateClient(handler), id, "  Saturday ");

        Assert.Equal(RoundRobinWriteOutcome.Success, outcome);
        Assert.Equal(("PATCH", $"/api/roundRobins/{id}"), (sentMethod, sentPath));
        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement data = body.RootElement.GetProperty("data");
        Assert.Equal(("roundRobins", id.ToString()), (data.GetProperty("type").GetString(), data.GetProperty("id").GetString()));
        JsonElement attributes = data.GetProperty("attributes");
        Assert.Equal("Saturday", attributes.GetProperty("name").GetString());
        Assert.Equal(Nine.AddHours(1), attributes.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal((30, 10, 3), (attributes.GetProperty("sessionMinutes").GetInt32(), attributes.GetProperty("changeoverMinutes").GetInt32(), attributes.GetProperty("sessionCount").GetInt32()));
        Assert.False(attributes.TryGetProperty("tabId", out _));
        Assert.False(attributes.TryGetProperty("subTabId", out _));
        Assert.False(attributes.TryGetProperty("eventId", out _));
        Assert.Equal((id, 3), (saved!.Id, saved.SessionCount));
    }

    [Fact]
    public async Task SendAnEmptyName_WhenTheNameIsBlank_ForUpdateAsync()
    {
        string? sentBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            return JsonApiResponse(HttpStatusCode.OK, new { data = Stored(Guid.NewGuid(), Guid.NewGuid(), name: null) });
        });

        await Update(CreateClient(handler), Guid.NewGuid(), "   ");

        using JsonDocument body = JsonDocument.Parse(sentBody!);
        Assert.Equal("", body.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("name").GetString());
    }

    [Fact]
    public async Task ReadTheStoredRoundRobinBack_WhenApiAnswersNoContent_ForUpdateAsync()
    {
        Guid id = Guid.NewGuid(), tabId = Guid.NewGuid();
        var methods = new List<string>();
        var handler = new StubHttpMessageHandler(request =>
        {
            methods.Add(request.Method.Method);
            return request.Method == HttpMethod.Patch
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : JsonApiResponse(HttpStatusCode.OK, new { data = Stored(id, tabId) });
        });

        (RoundRobinWriteOutcome outcome, RoundRobinDto? saved, _) = await Update(CreateClient(handler), id);

        Assert.Equal(RoundRobinWriteOutcome.Success, outcome);
        Assert.Equal(["PATCH", "GET"], methods);
        Assert.Equal((id, tabId, 3), (saved!.Id, saved.TabId, saved.SessionCount));
    }

    [Fact]
    public async Task ReturnNotFound_WhenTheRoundRobinIsGoneByTheTimeItIsReadBack_ForUpdateAsync()
    {
        var handler = new StubHttpMessageHandler(request => request.Method == HttpMethod.Patch
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        (RoundRobinWriteOutcome outcome, RoundRobinDto? saved, _) = await Update(CreateClient(handler), Guid.NewGuid());

        Assert.Equal(RoundRobinWriteOutcome.NotFound, outcome);
        Assert.Null(saved);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, RoundRobinWriteOutcome.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, RoundRobinWriteOutcome.NotFound)]
    public async Task MapTheStatus_ForUpdateAsync(HttpStatusCode status, RoundRobinWriteOutcome expected)
    {
        (RoundRobinWriteOutcome outcome, RoundRobinDto? saved, IReadOnlyList<FormError> errors) =
            await Update(CreateClient(StubHttpMessageHandler.RespondingWith(status)), Guid.NewGuid());

        Assert.Equal(expected, outcome);
        Assert.Null(saved);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task ReturnInvalidWithTheApisMessagePerField_WhenApiRefusesAValue_ForUpdateAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new object[]
            {
                new { status = "422", title = "Runs past the Event.", detail = "3 sessions would end after the Event ends.", source = new { pointer = "/data/attributes/startsAt" } }
            }
        });

        (RoundRobinWriteOutcome outcome, RoundRobinDto? saved, IReadOnlyList<FormError> errors) = await Update(CreateClient(handler), Guid.NewGuid());

        Assert.Equal(RoundRobinWriteOutcome.Invalid, outcome);
        Assert.Null(saved);
        Assert.Equal(new FormError("startsAt", "3 sessions would end after the Event ends."), Assert.Single(errors));
    }

    [Fact]
    public async Task ThrowRoundRobinDataUnavailableException_WhenApiFails_ForUpdateAsync()
    {
        ApiRoundRobinClient client = CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(() => Update(client, Guid.NewGuid()));
    }
}
