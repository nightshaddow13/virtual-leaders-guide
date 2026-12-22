using System.Net;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="ApiRoundRobinGridClient"/> (VLG1-7-11, #155): the read, the mapping and every outcome.</remarks>
public class ApiRoundRobinGridClientShould
{
    private static ApiRoundRobinGridClient CreateClient(HttpMessageHandler handler) =>
        ApiClientTestFactory.CreateRoundRobinGridClient(handler);

    [Fact]
    public async Task AskForTheRoundRobinsGridAndMapIt_ForGetAsync()
    {
        Guid roundRobinId = Guid.NewGuid(), sectionId = Guid.NewGuid(), groupId = Guid.NewGuid();
        var startsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);
        string? sentPath = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentPath = request.RequestUri!.AbsolutePath;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    sessions = new[] { new { number = 1, startsAt, endsAt = startsAt.AddMinutes(40) }, new { number = 2, startsAt = startsAt.AddMinutes(45), endsAt = startsAt.AddMinutes(85) } },
                    stations = new[] { new { sectionId, name = "Canoeing", sortOrder = 3 } },
                    rows = new[] { new { groupId, name = "Den 1", cells = new Guid?[] { sectionId, null } } }
                })
            };
        });

        (RoundRobinReadOutcome outcome, RoundRobinGridDto? grid) = await CreateClient(handler).GetAsync(roundRobinId, CancellationToken.None);

        Assert.Equal(RoundRobinReadOutcome.Success, outcome);
        Assert.Equal($"/api/roundRobinGrids/{roundRobinId}", sentPath);
        Assert.Equal([1, 2], grid!.Sessions.Select(s => s.Number));
        Assert.Equal(startsAt.AddMinutes(45), grid.Sessions[1].StartsAt);
        Assert.Equal(new GridStationDto(sectionId, "Canoeing", 3), grid.Stations.Single());
        Assert.Equal("Den 1", grid.Rows.Single().Name);
        Assert.Equal<Guid?>([sectionId, null], grid.Rows.Single().Cells);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, RoundRobinReadOutcome.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, RoundRobinReadOutcome.NotFound)]
    public async Task ReportTheTypedOutcomeWithNoGrid_ForGetAsync(HttpStatusCode status, RoundRobinReadOutcome expected)
    {
        (RoundRobinReadOutcome outcome, RoundRobinGridDto? grid) =
            await CreateClient(StubHttpMessageHandler.RespondingWith(status)).GetAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Null(grid);
    }

    [Fact]
    public async Task Throw_WhenApiAnswersWithAnUnexpectedStatus_ForGetAsync() =>
        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(() =>
            CreateClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError)).GetAsync(Guid.NewGuid(), CancellationToken.None));

    [Fact]
    public async Task Throw_WhenApiIsUnreachable_ForGetAsync() =>
        await Assert.ThrowsAsync<RoundRobinDataUnavailableException>(() =>
            CreateClient(StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down"))).GetAsync(Guid.NewGuid(), CancellationToken.None));
}
