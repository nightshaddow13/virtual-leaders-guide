using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// EF-model-level coverage of P7-2's (#146) <c>Groups</c> table, against the DbContext directly. The unique index
/// is only exercised with a same-case duplicate, for the reason <see cref="FacilitySchemaShould"/> gives; the
/// case-insensitive rule is covered through HTTP in <see cref="GroupsResourceShould"/>.
/// </remarks>
public class GroupSchemaShould : IAsyncLifetime
{
    private ApiWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task ThrowDbUpdateException_WhenTwoGroupsOnOneEventShareAName_ForSaveChanges()
    {
        Event @event = await _factory.CreateEventAsync();
        await _factory.CreateGroupAsync(@event.Id, "Den 1");

        await Assert.ThrowsAsync<DbUpdateException>(() => _factory.CreateGroupAsync(@event.Id, "Den 1", sortOrder: 1));
    }

    [Fact]
    public async Task AllowTheSameName_WhenTheGroupsAreOnDifferentEvents_ForSaveChanges()
    {
        Event first = await _factory.CreateEventAsync();
        Event second = await _factory.CreateEventAsync();
        await _factory.CreateGroupAsync(first.Id, "Den 1");

        Group group = await _factory.CreateGroupAsync(second.Id, "Den 1");

        Assert.Equal(second.Id, group.EventId);
    }

    [Fact]
    public async Task ThrowDbUpdateException_WhenNameIsAllWhitespace_ForSaveChanges()
    {
        Event @event = await _factory.CreateEventAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => _factory.CreateGroupAsync(@event.Id, "   "));
    }

    [Fact]
    public async Task CascadeDeleteGroups_WhenTheirEventIsDeleted_ForSaveChanges()
    {
        Event @event = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(@event.Id);

        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        db.Events.Remove(await db.Events.SingleAsync(e => e.Id == @event.Id));
        await db.SaveChangesAsync();

        Assert.False(await db.Groups.AnyAsync(g => g.Id == group.Id));
    }
}
