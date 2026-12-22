using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// EF-model-level coverage of the <c>RoundRobinGroups</c> schema (P7-10, #154): one row per (Round Robin, Group), a
/// distinct order within a Round Robin, and the two cascades - from the Round Robin, and from the Group, which is what
/// lets P7-5's Group delete clean up with no code of its own. Bypasses <see cref="RoundRobinGroupResourceDefinition"/>,
/// so these prove the database rules on their own.
/// </remarks>
public class RoundRobinGroupSchemaShould : IAsyncLifetime
{
    private ApiWebApplicationFactory _factory = null!;
    private Event _event = null!;
    private RoundRobin _roundRobin = null!;
    private Group _group = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
        _event = await _factory.CreateEventAsync();
        Tab tab = await _factory.CreateTabAsync(_event.Id);
        _roundRobin = await _factory.CreateRoundRobinAsync(_event.Id, tab.Id);
        _group = await _factory.CreateGroupAsync(_event.Id, "Den 1");
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task ThrowDbUpdateException_WhenTheSameGroupIsAddedTwice_ForSaveChanges()
    {
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, _group.Id);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, _group.Id, sortOrder: 1));
    }

    [Fact]
    public async Task ThrowDbUpdateException_WhenTwoGroupsOfARoundRobinShareASortOrder_ForSaveChanges()
    {
        Group other = await _factory.CreateGroupAsync(_event.Id, "Den 2", sortOrder: 1);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, _group.Id, sortOrder: 3);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, other.Id, sortOrder: 3));
    }

    [Fact]
    public async Task AllowTheSameGroup_WhenItTakesPartInTwoRoundRobins_ForSaveChanges()
    {
        Tab otherTab = await _factory.CreateTabAsync(_event.Id);
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, otherTab.Id);

        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, _group.Id);
        await _factory.CreateRoundRobinGroupAsync(_event.Id, other.Id, _group.Id);
    }

    [Fact]
    public async Task DeleteItsRows_WhenAGroupIsDeleted_ForSaveChanges()
    {
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, _group.Id);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        db.Groups.Remove(await db.Groups.SingleAsync(g => g.Id == _group.Id));
        await db.SaveChangesAsync();

        Assert.False(await db.RoundRobinGroups.AnyAsync());
        Assert.True(await db.RoundRobins.AnyAsync());
    }

    [Fact]
    public async Task DeleteItsRows_WhenARoundRobinIsDeleted_ForSaveChanges()
    {
        await _factory.CreateRoundRobinGroupAsync(_event.Id, _roundRobin.Id, _group.Id);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        db.RoundRobins.Remove(await db.RoundRobins.SingleAsync(r => r.Id == _roundRobin.Id));
        await db.SaveChangesAsync();

        Assert.False(await db.RoundRobinGroups.AnyAsync());
        Assert.True(await db.Groups.AnyAsync());
    }
}
