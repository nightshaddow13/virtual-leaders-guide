using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="ApiRoundRobinStationClient"/> (P7-9, #153): the request bodies and every outcome.</remarks>
public class ApiRoundRobinStationClientShould
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    private static ApiRoundRobinStationClient CreateClient(HttpMessageHandler handler) =>
        ApiClientTestFactory.CreateRoundRobinStationClient(handler);

    private static HttpResponseMessage JsonApiResponse<T>(HttpStatusCode status, T body)
    {
        var response = new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        return response;
    }

    [Fact]
    public async Task SendOnlyTheRoundRobinAndTheSection_WhenAdding_ForAddAsync()
    {
        Guid roundRobinId = Guid.NewGuid(), sectionId = Guid.NewGuid(), stationId = Guid.NewGuid();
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
                    type = "roundRobinStations", id = stationId.ToString(),
                    attributes = new { eventId = Guid.NewGuid(), roundRobinId, sectionId, sortOrder = 2 }
                }
            });
        });

        (RoundRobinStationWriteOutcome outcome, RoundRobinStationDto? station) =
            await CreateClient(handler).AddAsync(roundRobinId, sectionId, CancellationToken.None);

        Assert.Equal(RoundRobinStationWriteOutcome.Success, outcome);
        Assert.Equal(("POST", "/api/roundRobinStations"), (sentMethod, sentPath));
        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement data = body.RootElement.GetProperty("data");
        Assert.Equal("roundRobinStations", data.GetProperty("type").GetString());
        JsonElement attributes = data.GetProperty("attributes");
        Assert.Equal(roundRobinId, attributes.GetProperty("roundRobinId").GetGuid());
        Assert.Equal(sectionId, attributes.GetProperty("sectionId").GetGuid());
        Assert.False(attributes.TryGetProperty("eventId", out _));
        Assert.False(attributes.TryGetProperty("sortOrder", out _));
        Assert.Equal((stationId, roundRobinId, sectionId, 2), (station!.Id, station.RoundRobinId, station.SectionId, station.SortOrder));
    }

    [Fact]
    public async Task ReportForbidden_WhenApiRefusesTheCaller_ForAddAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden);

        (RoundRobinStationWriteOutcome outcome, RoundRobinStationDto? station) =
            await CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(RoundRobinStationWriteOutcome.Forbidden, outcome);
        Assert.Null(station);
    }

    [Fact]
    public async Task ReportInvalid_WhenTheSectionCannotBeAStationHere_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(
            HttpStatusCode.UnprocessableEntity,
            new { errors = new[] { new { status = "422", title = "Not a Section on this screen.", source = new { pointer = "/data/attributes/sectionId" } } } }));

        (RoundRobinStationWriteOutcome outcome, _) =
            await CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(RoundRobinStationWriteOutcome.Invalid, outcome);
    }

    [Fact]
    public async Task ReportAlreadyStation_WhenApiAnswersStationDuplicate_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(
            HttpStatusCode.Conflict,
            new { errors = new[] { new { status = "409", code = "station-duplicate", title = "Resource conflict." } } }));

        (RoundRobinStationWriteOutcome outcome, _) =
            await CreateClient(handler).AddAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(RoundRobinStationWriteOutcome.AlreadyStation, outcome);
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
    public async Task DeleteTheStationRow_WhenRemoving_ForRemoveAsync()
    {
        Guid stationId = Guid.NewGuid();
        string? sentMethod = null;
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentMethod = request.Method.Method;
            sentPath = request.RequestUri!.AbsolutePath;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        RoundRobinStationWriteOutcome outcome = await CreateClient(handler).RemoveAsync(stationId, CancellationToken.None);

        Assert.Equal(RoundRobinStationWriteOutcome.Success, outcome);
        Assert.Equal(("DELETE", $"/api/roundRobinStations/{stationId}"), (sentMethod, sentPath));
    }

    [Fact]
    public async Task CountAsSuccess_WhenTheStationIsAlreadyGone_ForRemoveAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound);

        RoundRobinStationWriteOutcome outcome = await CreateClient(handler).RemoveAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(RoundRobinStationWriteOutcome.Success, outcome);
    }

    [Fact]
    public async Task ReportForbidden_WhenApiRefusesTheCaller_ForRemoveAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden);

        RoundRobinStationWriteOutcome outcome = await CreateClient(handler).RemoveAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(RoundRobinStationWriteOutcome.Forbidden, outcome);
    }

    [Fact]
    public async Task Throw_WhenApiAnswersUnexpectedly_ForRemoveAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(handler).RemoveAsync(Guid.NewGuid(), CancellationToken.None));
    }
}
