using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// EF-model-level coverage of the <c>RoundRobins</c> schema (P7-6, #150): one Round Robin per screen, the CHECK
/// ranges, and the Restrict on its Tab and Sub Tab foreign keys. Bypasses
/// <see cref="RoundRobinResourceDefinition"/>, so these prove the database backstops on their own.
/// </remarks>
public class RoundRobinSchemaShould : IAsyncLifetime
{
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThrowDbUpdateException_WhenASecondRoundRobinTakesTheSameScreen_ForSaveChanges(bool useSubTab)
    {
        Guid? subTabId = useSubTab ? (await _factory.CreateSubTabAsync(_event.Id, _tab.Id)).Id : null;
        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTabId);

        await Assert.ThrowsAsync<DbUpdateException>(() => _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTabId));
    }

    [Fact]
    public async Task AllowBoth_WhenTheBareTabAndItsSubTabEachHoldARoundRobin_ForSaveChanges()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);

        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);
    }

    [Theory]
    [InlineData(0, 40, 5)]
    [InlineData(7, 40, 5)]
    [InlineData(4, 4, 5)]
    [InlineData(4, 241, 5)]
    [InlineData(4, 40, -1)]
    [InlineData(4, 40, 61)]
    public async Task ThrowDbUpdateException_WhenATimingNumberIsOutOfRange_ForSaveChanges(
        int sessionCount, int sessionMinutes, int changeoverMinutes) =>
        await Assert.ThrowsAsync<DbUpdateException>(() => _factory.CreateRoundRobinAsync(
            _event.Id, _tab.Id, sessionMinutes: sessionMinutes, changeoverMinutes: changeoverMinutes, sessionCount: sessionCount));

    [Theory]
    [InlineData(1, 5, 0)]
    [InlineData(6, 240, 60)]
    public async Task Accept_WhenTheTimingNumbersSitOnTheirLimits_ForSaveChanges(
        int sessionCount, int sessionMinutes, int changeoverMinutes) =>
        await _factory.CreateRoundRobinAsync(
            _event.Id, _tab.Id, sessionMinutes: sessionMinutes, changeoverMinutes: changeoverMinutes, sessionCount: sessionCount);

    [Fact]
    public async Task StoreNull_WhenTheNameIsBlank_ForSaveChanges()
    {
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, name: "   ");

        Assert.Null(roundRobin.Name);
    }

    [Fact]
    public async Task ThrowDbUpdateException_WhenATabIsDeletedWhileARoundRobinReferencesIt_ForSaveChanges()
    {
        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        db.Tabs.Remove(await db.Tabs.SingleAsync(t => t.Id == _tab.Id));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task ThrowDbUpdateException_WhenASubTabIsDeletedWhileARoundRobinReferencesIt_ForSaveChanges()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        db.SubTabs.Remove(await db.SubTabs.SingleAsync(s => s.Id == subTab.Id));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public void ComputeWhenTheLastSessionEnds_FromTheTimingNumbers()
    {
        var roundRobin = RoundRobin.Create(
            Guid.NewGuid(), Guid.NewGuid(), null, new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero),
            sessionMinutes: 40, changeoverMinutes: 5, sessionCount: 4);

        Assert.Equal(new DateTimeOffset(2026, 6, 13, 11, 55, 0, TimeSpan.Zero), roundRobin.EndsAt([]));
    }
}
