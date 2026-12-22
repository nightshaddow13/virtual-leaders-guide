using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="ApiRoundRobinBreakClient"/> (P7-18, #247): the request body, the read, and every outcome.</remarks>
public class ApiRoundRobinBreakClientShould
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    private static ApiRoundRobinBreakClient CreateClient(HttpMessageHandler handler) =>
        ApiClientTestFactory.CreateRoundRobinBreakClient(handler);

    private static HttpResponseMessage JsonApiResponse<T>(HttpStatusCode status, T body)
    {
        var response = new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        return response;
    }

    private static object BreakResource(Guid id, Guid roundRobinId, int after, int minutes, string? label) => new
    {
        type = "roundRobinBreaks", id = id.ToString(), attributes = new { eventId = Guid.NewGuid(), roundRobinId, afterSession = after, minutes, label }
    };

    [Fact]
    public async Task SendTheRoundRobinSessionLengthAndTrimmedLabel_WhenAdding_ForAddAsync()
    {
        Guid roundRobinId = Guid.NewGuid(), breakId = Guid.NewGuid();
        string? sentBody = null;
        string? sentMethod = null;
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            sentMethod = request.Method.Method;
            sentPath = request.RequestUri!.AbsolutePath;
            return JsonApiResponse(HttpStatusCode.Created, new { data = BreakResource(breakId, roundRobinId, 2, 30, "Snack break") });
        });

        (RoundRobinBreakWriteOutcome outcome, RoundRobinBreakDto? added, IReadOnlyList<FormError> errors) =
            await CreateClient(handler).AddAsync(roundRobinId, 2, 30, "  Snack break ", CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Success, outcome);
        Assert.Empty(errors);
        Assert.Equal(("POST", "/api/roundRobinBreaks"), (sentMethod, sentPath));
        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement attributes = body.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal(
            (roundRobinId, 2, 30, "Snack break"),
            (attributes.GetProperty("roundRobinId").GetGuid(), attributes.GetProperty("afterSession").GetInt32(),
                attributes.GetProperty("minutes").GetInt32(), attributes.GetProperty("label").GetString()));
        Assert.Equal((breakId, 2, 30, "Snack break"), (added!.Id, added.AfterSession, added.Minutes, added.Label));
    }

    [Fact]
    public async Task LeaveTheLabelOffTheWire_WhenItIsBlank_ForAddAsync()
    {
        string? sentBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            return JsonApiResponse(HttpStatusCode.Created, new { data = BreakResource(Guid.NewGuid(), Guid.NewGuid(), 1, 15, null) });
        });

        await CreateClient(handler).AddAsync(Guid.NewGuid(), 1, 15, "   ", CancellationToken.None);

        Assert.DoesNotContain("label", sentBody!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReturnForbidden_WhenApiRefusesTheCaller_ForAddAsync()
    {
        (RoundRobinBreakWriteOutcome outcome, _, _) = await CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden))
            .AddAsync(Guid.NewGuid(), 1, 15, null, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Forbidden, outcome);
    }

    [Fact]
    public async Task ReturnInvalidWithEachFieldsMessage_WhenApiRespondsWithUnprocessable_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[]
            {
                new { status = "422", title = "Length is out of range.", detail = "A Break lasts 5 to 120 minutes.", source = new { pointer = "/data/attributes/minutes" } },
                new { status = "422", title = "Label is too long.", detail = (string?)null, source = new { pointer = "/data/attributes/label" } }
            }
        }));

        (RoundRobinBreakWriteOutcome outcome, _, IReadOnlyList<FormError> errors) =
            await CreateClient(handler).AddAsync(Guid.NewGuid(), 1, 4, null, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Invalid, outcome);
        Assert.Equal(
            [new FormError("minutes", "A Break lasts 5 to 120 minutes."), new FormError("label", "Label is too long.")],
            errors);
    }

    [Fact]
    public async Task ReturnAlreadyExists_WhenTheGapHasABreak_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(HttpStatusCode.Conflict, new
        {
            errors = new[] { new { status = "409", code = "break-exists", title = "Conflict", detail = "x" } }
        }));

        (RoundRobinBreakWriteOutcome outcome, _, _) = await CreateClient(handler).AddAsync(Guid.NewGuid(), 2, 30, null, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.AlreadyExists, outcome);
    }

    [Fact]
    public async Task Throw_WhenAConflictCarriesAnotherCode_ForAddAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(HttpStatusCode.Conflict, new
        {
            errors = new[] { new { status = "409", code = "something-else", title = "Conflict", detail = "x" } }
        }));

        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(handler).AddAsync(Guid.NewGuid(), 2, 30, null, CancellationToken.None));
    }

    [Fact]
    public async Task Throw_WhenApiIsUnavailable_ForAddAsync()
    {
        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")))
                .AddAsync(Guid.NewGuid(), 2, 30, null, CancellationToken.None));
    }

    [Fact]
    public async Task FilterByRoundRobinAndSortBySessionAndMapEveryBreak_ForListAsync()
    {
        Guid roundRobinId = Guid.NewGuid();
        string? sentQuery = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentQuery = Uri.UnescapeDataString(request.RequestUri!.Query);
            return JsonApiResponse(HttpStatusCode.OK, new
            {
                data = new[]
                {
                    BreakResource(Guid.NewGuid(), roundRobinId, 1, 15, null),
                    BreakResource(Guid.NewGuid(), roundRobinId, 3, 30, "Lunch")
                }
            });
        });

        IReadOnlyList<RoundRobinBreakDto> breaks = await CreateClient(handler).ListAsync(roundRobinId, CancellationToken.None);

        Assert.Contains($"filter=equals(roundRobinId,'{roundRobinId}')", sentQuery, StringComparison.Ordinal);
        Assert.Contains("sort=afterSession", sentQuery, StringComparison.Ordinal);
        Assert.Equal([(1, 15, "Break"), (3, 30, "Lunch")], breaks.Select(b => (b.AfterSession, b.Minutes, b.Title)));
    }

    [Fact]
    public async Task ReturnNothing_WhenTheCallerMayNotRead_ForListAsync() =>
        Assert.Empty(await CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden)).ListAsync(Guid.NewGuid(), CancellationToken.None));

    [Fact]
    public async Task PatchTheBreakWithEveryAttributeAndATrimmedLabel_ForUpdateAsync()
    {
        Guid roundRobinId = Guid.NewGuid(), breakId = Guid.NewGuid();
        string? sentBody = null;
        string? sentMethod = null;
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            sentMethod = request.Method.Method;
            sentPath = request.RequestUri!.AbsolutePath;
            return JsonApiResponse(HttpStatusCode.OK, new { data = BreakResource(breakId, roundRobinId, 3, 45, "Lunch") });
        });

        (RoundRobinBreakWriteOutcome outcome, RoundRobinBreakDto? changed, IReadOnlyList<FormError> errors) =
            await CreateClient(handler).UpdateAsync(breakId, 3, 45, "  Lunch ", CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Success, outcome);
        Assert.Empty(errors);
        Assert.Equal(("PATCH", $"/api/roundRobinBreaks/{breakId}"), (sentMethod, sentPath));
        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement data = body.RootElement.GetProperty("data");
        JsonElement attributes = data.GetProperty("attributes");
        Assert.Equal(breakId.ToString(), data.GetProperty("id").GetString());
        Assert.Equal(
            (3, 45, "Lunch"),
            (attributes.GetProperty("afterSession").GetInt32(), attributes.GetProperty("minutes").GetInt32(), attributes.GetProperty("label").GetString()));
        Assert.False(attributes.TryGetProperty("roundRobinId", out _));
        Assert.Equal((3, 45, "Lunch"), (changed!.AfterSession, changed.Minutes, changed.Label));
    }

    [Fact]
    public async Task SendABlankLabelAsAnEmptyString_SoTheStoredOneIsCleared_ForUpdateAsync()
    {
        string? sentBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        (RoundRobinBreakWriteOutcome outcome, RoundRobinBreakDto? changed, _) =
            await CreateClient(handler).UpdateAsync(Guid.NewGuid(), 2, 30, "   ", CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Success, outcome);
        Assert.Null(changed);
        using JsonDocument body = JsonDocument.Parse(sentBody!);
        Assert.Equal("", body.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("label").GetString());
    }

    [Fact]
    public async Task ReturnForbidden_WhenApiRefusesTheCaller_ForUpdateAsync()
    {
        (RoundRobinBreakWriteOutcome outcome, _, _) = await CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden))
            .UpdateAsync(Guid.NewGuid(), 2, 30, null, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Forbidden, outcome);
    }

    [Fact]
    public async Task ReturnNotFound_WhenTheBreakIsGone_ForUpdateAsync()
    {
        (RoundRobinBreakWriteOutcome outcome, _, _) = await CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound))
            .UpdateAsync(Guid.NewGuid(), 2, 30, null, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.NotFound, outcome);
    }

    [Fact]
    public async Task ReturnInvalidWithEachFieldsMessage_WhenApiRespondsWithUnprocessable_ForUpdateAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[]
            {
                new { status = "422", title = "Length is out of range.", detail = "A Break lasts 5 to 120 minutes.", source = new { pointer = "/data/attributes/minutes" } }
            }
        }));

        (RoundRobinBreakWriteOutcome outcome, _, IReadOnlyList<FormError> errors) =
            await CreateClient(handler).UpdateAsync(Guid.NewGuid(), 2, 400, null, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Invalid, outcome);
        Assert.Equal([new FormError("minutes", "A Break lasts 5 to 120 minutes.")], errors);
    }

    [Fact]
    public async Task ReturnAlreadyExists_WhenTheGapHasABreak_ForUpdateAsync()
    {
        var handler = new StubHttpMessageHandler(_ => JsonApiResponse(HttpStatusCode.Conflict, new
        {
            errors = new[] { new { status = "409", code = "break-exists", title = "Conflict.", detail = "There is already a Break after Session 2." } }
        }));

        (RoundRobinBreakWriteOutcome outcome, _, _) =
            await CreateClient(handler).UpdateAsync(Guid.NewGuid(), 2, 30, null, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.AlreadyExists, outcome);
    }

    [Fact]
    public async Task Throw_WhenApiIsUnavailable_ForUpdateAsync()
    {
        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")))
                .UpdateAsync(Guid.NewGuid(), 2, 30, null, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteTheBreak_ForRemoveAsync()
    {
        Guid breakId = Guid.NewGuid();
        string? sentMethod = null;
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentMethod = request.Method.Method;
            sentPath = request.RequestUri!.AbsolutePath;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        RoundRobinBreakWriteOutcome outcome = await CreateClient(handler).RemoveAsync(breakId, CancellationToken.None);

        Assert.Equal(RoundRobinBreakWriteOutcome.Success, outcome);
        Assert.Equal(("DELETE", $"/api/roundRobinBreaks/{breakId}"), (sentMethod, sentPath));
    }

    [Fact]
    public async Task CountABreakThatIsAlreadyGoneAsRemoved_ForRemoveAsync() =>
        Assert.Equal(
            RoundRobinBreakWriteOutcome.Success,
            await CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)).RemoveAsync(Guid.NewGuid(), CancellationToken.None));

    [Fact]
    public async Task ReturnForbidden_WhenApiRefusesTheCaller_ForRemoveAsync() =>
        Assert.Equal(
            RoundRobinBreakWriteOutcome.Forbidden,
            await CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden)).RemoveAsync(Guid.NewGuid(), CancellationToken.None));

    [Fact]
    public async Task Throw_WhenApiAnswersWithAServerError_ForRemoveAsync()
    {
        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(
            () => CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError))
                .RemoveAsync(Guid.NewGuid(), CancellationToken.None));
    }
}
