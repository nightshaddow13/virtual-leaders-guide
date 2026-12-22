using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;
using VirtualLeadersGuide.Api.RoundRobins;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Coverage for <c>GET /api/roundRobinGrids/{id}</c> (VLG1-7-11, #155; ADR-0086): the resolved grid, Admin/assigned-Director
/// scoping, and that the grid follows participation and timing with no write step.
/// </remarks>
public class RoundRobinGridEndpointShould : IAsyncLifetime
{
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

    private HttpClient AdminClient() =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.AdminRoleClaim()]);

    private HttpClient DirectorClient(Guid eventId) =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.DirectorRoleClaim(eventId)]);

    private static string Url(Guid id) => $"/api/roundRobinGrids/{id}";

    private async Task<(Section Canoeing, Section Shooting, Group Den1, Group Den2, RoundRobinStation StationOne, RoundRobinGroup RowTwo)> SeedAsync()
    {
        Section canoeing = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Canoeing", 0);
        Section shooting = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Shooting", 1);
        Group den1 = await _factory.CreateGroupAsync(_event.Id, "Den 1", 0);
        Group den2 = await _factory.CreateGroupAsync(_event.Id, "Den 2", 1);
        RoundRobinStation stationOne = await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, canoeing.Id, 0);
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, shooting.Id, 1);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, den1.Id, 0);
        RoundRobinGroup rowTwo = await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, den2.Id, 1);
        return (canoeing, shooting, den1, den2, stationOne, rowTwo);
    }

    [Fact]
    public async Task ReturnTheResolvedGrid_ForAnAdmin_ForGet()
    {
        (Section canoeing, Section shooting, Group den1, Group den2, _, _) = await SeedAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await client.GetAsync(Url(_roundRobin.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        RoundRobinGridResponse grid = (await response.Content.ReadFromJsonAsync<RoundRobinGridResponse>())!;
        Assert.Equal(["Canoeing", "Shooting"], grid.Stations.Select(s => s.Name));
        Assert.Equal(["Den 1", "Den 2"], grid.Rows.Select(r => r.Name));
        Assert.Equal([den1.Id, den2.Id], grid.Rows.Select(r => r.GroupId));
        Assert.Equal<Guid?>([canoeing.Id, shooting.Id, canoeing.Id, shooting.Id], grid.Rows[0].Cells);
        Assert.Equal<Guid?>([shooting.Id, canoeing.Id, shooting.Id, canoeing.Id], grid.Rows[1].Cells);
        Assert.Equal([1, 2, 3, 4], grid.Sessions.Select(s => s.Number));
        Assert.Equal(_roundRobin.StartsAt.AddMinutes(45), grid.Sessions[1].StartsAt);
    }

    [Fact]
    public async Task ReturnNoRowsAndNoStations_WhenNothingTakesPart_ForGet()
    {
        using HttpClient client = AdminClient();

        RoundRobinGridResponse grid = (await client.GetFromJsonAsync<RoundRobinGridResponse>(Url(_roundRobin.Id)))!;

        Assert.Empty(grid.Rows);
        Assert.Empty(grid.Stations);
        Assert.Equal(4, grid.Sessions.Count);
    }

    [Fact]
    public async Task ReturnTheGrid_ForADirectorAssignedToTheEvent_ForGet()
    {
        await SeedAsync();
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await client.GetAsync(Url(_roundRobin.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Refuse_ForADirectorAssignedToAnotherEvent_ForGet()
    {
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await client.GetAsync(Url(_roundRobin.Id));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReturnNotFound_ForAnAdminAskingForAnUnknownId_ForGet()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await client.GetAsync(Url(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Refuse_ForADirectorAskingForAnUnknownId_ForGet()
    {
        using HttpClient client = DirectorClient(_event.Id);

        HttpResponseMessage response = await client.GetAsync(Url(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Refuse_WhenTheCallerCarriesOnlyTheInternalKey_ForGet()
    {
        using HttpClient client = _factory.CreateAuthenticatedClient();

        HttpResponseMessage response = await client.GetAsync(Url(_roundRobin.Id));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task TimeTheSessionsAroundABreak_ForGet()
    {
        await SeedAsync();
        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 30);
        using HttpClient client = AdminClient();

        RoundRobinGridResponse grid = (await client.GetFromJsonAsync<RoundRobinGridResponse>(Url(_roundRobin.Id)))!;

        Assert.Equal(
            [_roundRobin.StartsAt, _roundRobin.StartsAt.AddMinutes(45), _roundRobin.StartsAt.AddMinutes(115), _roundRobin.StartsAt.AddMinutes(160)],
            grid.Sessions.Select(s => s.StartsAt));
    }

    [Fact]
    public async Task FollowAGroupBeingRemoved_WithNoWriteStep_ForGet()
    {
        (_, _, _, _, _, RoundRobinGroup rowTwo) = await SeedAsync();
        using HttpClient client = AdminClient();
        await RemoveAsync(db => db.RoundRobinGroups.Where(g => g.Id == rowTwo.Id));

        RoundRobinGridResponse grid = (await client.GetFromJsonAsync<RoundRobinGridResponse>(Url(_roundRobin.Id)))!;

        Assert.Equal(["Den 1"], grid.Rows.Select(r => r.Name));
    }

    [Fact]
    public async Task FollowAStationBeingRemoved_WithNoWriteStep_ForGet()
    {
        (Section canoeing, Section shooting, _, _, RoundRobinStation stationOne, _) = await SeedAsync();
        using HttpClient client = AdminClient();
        await RemoveAsync(db => db.RoundRobinStations.Where(s => s.Id == stationOne.Id));

        RoundRobinGridResponse grid = (await client.GetFromJsonAsync<RoundRobinGridResponse>(Url(_roundRobin.Id)))!;

        Assert.Equal(["Shooting"], grid.Stations.Select(s => s.Name));
        Assert.Equal<Guid?>([shooting.Id, null, shooting.Id, null], grid.Rows[0].Cells);
        Assert.DoesNotContain(canoeing.Id, grid.Rows.SelectMany(r => r.Cells).OfType<Guid>());
    }

    [Fact]
    public async Task FollowTheSessionCountBeingLowered_WithNoWriteStep_ForGet()
    {
        await SeedAsync();
        using HttpClient client = AdminClient();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
            RoundRobin stored = db.RoundRobins.Single(r => r.Id == _roundRobin.Id);
            stored.SessionCount = 2;
            await db.SaveChangesAsync();
        }

        RoundRobinGridResponse grid = (await client.GetFromJsonAsync<RoundRobinGridResponse>(Url(_roundRobin.Id)))!;

        Assert.Equal(2, grid.Sessions.Count);
        Assert.All(grid.Rows, row => Assert.Equal(2, row.Cells.Count));
    }

    private async Task RemoveAsync<T>(Func<VirtualLeadersGuideDbContext, IQueryable<T>> rows) where T : class
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        db.RemoveRange(rows(db));
        await db.SaveChangesAsync();
    }
}
