using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// EF-model-level coverage of the <c>RoundRobinStations</c> schema (P7-9, #153): one row per (Round Robin, Section),
/// and the two cascades - from the Round Robin, and from the Section (ADR-0064's amendment). Bypasses
/// <see cref="RoundRobinStationResourceDefinition"/>, so these prove the database rules on their own.
/// </remarks>
public class RoundRobinStationSchemaShould : IAsyncLifetime
{
    private ApiWebApplicationFactory _factory = null!;
    private Event _event = null!;
    private Tab _tab = null!;
    private RoundRobin _roundRobin = null!;
    private Section _section = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
        _event = await _factory.CreateEventAsync();
        _tab = await _factory.CreateTabAsync(_event.Id);
        _roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        _section = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id);
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task ThrowDbUpdateException_WhenTheSameSectionIsAddedTwice_ForSaveChanges()
    {
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, _section.Id);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, _section.Id, sortOrder: 1));
    }

    [Fact]
    public async Task ThrowDbUpdateException_WhenTwoStationsOfARoundRobinShareASortOrder_ForSaveChanges()
    {
        Section other = await _factory.CreateSectionUnderTabAsync(_event.Id, _tab.Id, "Field Games");
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, _section.Id, sortOrder: 3);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, other.Id, sortOrder: 3));
    }

    [Fact]
    public async Task AllowTheSameSortOrder_WhenItIsInTwoRoundRobins_ForSaveChanges()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);
        Section otherSection = await _factory.CreateSectionUnderSubTabAsync(_event.Id, subTab.Id);

        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, _section.Id, sortOrder: 0);
        await _factory.CreateRoundRobinStationAsync(_event.Id, other.Id, otherSection.Id, sortOrder: 0);
    }

    [Fact]
    public async Task AllowTheSameSection_WhenItIsAStationOfTwoRoundRobins_ForSaveChanges()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);

        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, _section.Id);
        await _factory.CreateRoundRobinStationAsync(_event.Id, other.Id, _section.Id);
    }

    [Fact]
    public async Task DeleteItsStations_WhenASectionIsDeleted_ForSaveChanges()
    {
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, _section.Id);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        db.Sections.Remove(await db.Sections.SingleAsync(s => s.Id == _section.Id));
        await db.SaveChangesAsync();

        Assert.False(await db.RoundRobinStations.AnyAsync());
        Assert.True(await db.RoundRobins.AnyAsync());
    }

    [Fact]
    public async Task DeleteItsStations_WhenARoundRobinIsDeleted_ForSaveChanges()
    {
        await _factory.CreateRoundRobinStationAsync(_event.Id, _roundRobin.Id, _section.Id);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        db.RoundRobins.Remove(await db.RoundRobins.SingleAsync(r => r.Id == _roundRobin.Id));
        await db.SaveChangesAsync();

        Assert.False(await db.RoundRobinStations.AnyAsync());
        Assert.True(await db.Sections.AnyAsync());
    }
}
