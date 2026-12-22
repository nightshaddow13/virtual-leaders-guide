using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="ApiRoundRobinGroupClient"/> (P7-10, #154): the read, the request bodies and every outcome.</remarks>
public class ApiRoundRobinGroupClientShould
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    private static ApiRoundRobinGroupClient CreateClient(HttpMessageHandler handler) =>
        ApiClientTestFactory.CreateRoundRobinGroupClient(handler);

    private static HttpResponseMessage JsonApiResponse<T>(HttpStatusCode status, T body)
    {
        var response = new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        return response;
    }

    [Fact]
    public async Task AskForTheRoundRobinsRowsInOrderAndMapThem_ForListAsync()
    {
        Guid roundRobinId = Guid.NewGuid(), groupId = Guid.NewGuid(), rowId = Guid.NewGuid();
        string? sentQuery = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentQuery = Uri.UnescapeDataString(request.RequestUri!.Query);
            return JsonApiResponse(HttpStatusCode.OK, new
            {
                data = new[]
                {
                    new
                    {
                        type = "roundRobinGroups", id = rowId.ToString(),
                        attributes = new { eventId = Guid.NewGuid(), roundRobinId, groupId, sortOrder = 3 }
                    }
                }
            });
        });

        (RoundRobinReadOutcome outcome, IReadOnlyList<RoundRobinGroupDto> groups) =
            await CreateClient(handler).ListAsync(roundRobinId, CancellationToken.None);

        Assert.Equal(RoundRobinReadOutcome.Success, outcome);
        Assert.Contains($"filter=equals(roundRobinId,'{roundRobinId}')", sentQuery);
        Assert.Contains("sort=sortOrder", sentQuery);
        Assert.Contains("page[size]=9999", sentQuery);
        RoundRobinGroupDto row = Assert.Single(groups);
        Assert.Equal((rowId, roundRobinId, groupId, 3), (row.Id, row.RoundRobinId, row.GroupId, row.SortOrder));
    }

    [Fact]
    public async Task ReportForbiddenWithNoRows_WhenApiRefusesTheCaller_ForListAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden);

        (RoundRobinReadOutcome outcome, IReadOnlyList<RoundRobinGroupDto> groups) =
            await CreateClient(handler).ListAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(RoundRobinReadOutcome.Forbidden, outcome);
        Assert.Empty(groups);
    }

    [Fact]
    public async Task Throw_WhenApiAnswersUnexpectedly_ForListAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(handler).ListAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task SendOnlyTheRoundRobinAndTheGroup_WhenAdding_ForAddAsync()
    {
        Guid roundRobinId = Guid.NewGuid(), groupId = Guid.NewGuid(), rowId = Guid.NewGuid();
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
                data = new
                {
                    type = "roundRobinGroups", id = rowId.ToString(),
                    attributes = new { eventId = Guid.NewGuid(), roundRobinId, groupId, sortOrder = 2 }
                }
            });
        });

        (ParticipationWriteOutcome outcome, RoundRobinGroupDto? row) =
            await CreateClient(handler).AddAsync(roundRobinId, groupId, CancellationToken.None);

        Assert.Equal(ParticipationWriteOutcome.Success, outcome);
        Assert.Equal(("POST", "/api/roundRobinGroups"), (sentMethod, sentPath));
        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement data = body.RootElement.GetProperty("data");
        Assert.Equal("roundRobinGroups", data.GetProperty("type").GetString());
        JsonElement attributes = data.GetProperty("attributes");
        Assert.Equal(roundRobinId, attributes.GetProperty("roundRobinId").GetGuid());
        Assert.Equal(groupId, attributes.GetProperty("groupId").GetGuid());
        Assert.False(attributes.TryGetProperty("eventId", out _));
        Assert.False(attributes.TryGetProperty("sortOrder", out _));
        Assert.Equal((rowId, roundRobinId, groupId, 2), (row!.Id, row.RoundRobinId, row.GroupId, row.SortOrder));
    }

    [Fact]
    public async Task ReportForbidden_WhenApiRefusesTheCaller_ForAddAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden);

        (ParticipationWriteOutcome outcome, RoundRobinGroupDto? row) =
            await CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ParticipationWriteOutcome.Forbidden, outcome);
        Assert.Null(row);
    }

    [Fact]
    public async Task ReportInvalid_WhenTheGroupCannotTakePartHere_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(
            HttpStatusCode.UnprocessableEntity,
            new { errors = new[] { new { status = "422", title = "Not a Group on this Event.", source = new { pointer = "/data/attributes/groupId" } } } }));

        (ParticipationWriteOutcome outcome, _) =
            await CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ParticipationWriteOutcome.Invalid, outcome);
    }

    [Fact]
    public async Task ReportAlreadyTakingPart_WhenApiAnswersRoundRobinGroupDuplicate_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(
            HttpStatusCode.Conflict,
            new { errors = new[] { new { status = "409", code = "round-robin-group-duplicate", title = "Resource conflict." } } }));

        (ParticipationWriteOutcome outcome, _) =
            await CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ParticipationWriteOutcome.AlreadyTakingPart, outcome);
    }

    [Fact]
    public async Task Throw_WhenAConflictCarriesAnUnknownCode_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(
            HttpStatusCode.Conflict,
            new { errors = new[] { new { status = "409", code = "something-else", title = "Resource conflict." } } }));

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Throw_WhenApiAnswersUnexpectedly_ForAddAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task DeleteTheRow_WhenRemoving_ForRemoveAsync()
    {
        Guid rowId = Guid.NewGuid();
        string? sentMethod = null;
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentMethod = request.Method.Method;
            sentPath = request.RequestUri!.AbsolutePath;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        ParticipationWriteOutcome outcome = await CreateClient(handler).RemoveAsync(rowId, CancellationToken.None);

        Assert.Equal(ParticipationWriteOutcome.Success, outcome);
        Assert.Equal(("DELETE", $"/api/roundRobinGroups/{rowId}"), (sentMethod, sentPath));
    }

    [Fact]
    public async Task CountAsSuccess_WhenTheRowIsAlreadyGone_ForRemoveAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound);

        ParticipationWriteOutcome outcome = await CreateClient(handler).RemoveAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ParticipationWriteOutcome.Success, outcome);
    }

    [Fact]
    public async Task ReportForbidden_WhenApiRefusesTheCaller_ForRemoveAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden);

        ParticipationWriteOutcome outcome = await CreateClient(handler).RemoveAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ParticipationWriteOutcome.Forbidden, outcome);
    }

    [Fact]
    public async Task Throw_WhenApiAnswersUnexpectedly_ForRemoveAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(handler).RemoveAsync(Guid.NewGuid(), CancellationToken.None));
    }
}
