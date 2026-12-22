using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// EF-model-level coverage of the <c>RoundRobinBreaks</c> schema (P7-18, #247): one Break per gap, the check
/// constraints, the cascade from the Round Robin, and the Session arithmetic that counts a Break in place of the
/// changeover (ADR-0085). Bypasses <see cref="RoundRobinBreakResourceDefinition"/>, so these prove the database rules
/// on their own.
/// </remarks>
public class RoundRobinBreakSchemaShould : IAsyncLifetime
{
    private static readonly DateTimeOffset Morning = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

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

    [Fact]
    public async Task ThrowDbUpdateException_WhenTheSameGapGetsTwoBreaks_ForSaveChanges()
    {
        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 10));
    }

    [Fact]
    public async Task AllowTheSameGap_WhenItIsInTwoRoundRobins_ForSaveChanges()
    {
        SubTab subTab = await _factory.CreateSubTabAsync(_event.Id, _tab.Id);
        RoundRobin other = await _factory.CreateRoundRobinAsync(_event.Id, _tab.Id, subTab.Id);

        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        await _factory.CreateRoundRobinBreakAsync(_event.Id, other.Id, afterSession: 2);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(2, 4)]
    [InlineData(2, 121)]
    public async Task ThrowDbUpdateException_WhenAValueIsOutOfRange_ForSaveChanges(int afterSession, int minutes)
    {
        await Assert.ThrowsAsync<DbUpdateException>(
            () => _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession, minutes));
    }

    [Fact]
    public async Task ThrowSqliteException_WhenTheLabelIsOnlyWhitespace_ForSql()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(async () =>
        {
            db.RoundRobinBreaks.Add(new RoundRobinBreak
            {
                Id = Guid.NewGuid(), EventId = _event.Id, RoundRobinId = _roundRobin.Id, AfterSession = 1, Minutes = 30
            });
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("UPDATE RoundRobinBreaks SET Label = '   '");
        });
    }

    [Fact]
    public async Task DeleteItsBreaks_WhenARoundRobinIsDeleted_ForSaveChanges()
    {
        await _factory.CreateRoundRobinBreakAsync(_event.Id, _roundRobin.Id, afterSession: 2);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();

        db.RoundRobins.Remove(await db.RoundRobins.SingleAsync(r => r.Id == _roundRobin.Id));
        await db.SaveChangesAsync();

        Assert.False(await db.RoundRobinBreaks.AnyAsync());
    }

    [Fact]
    public void ReplaceTheChangeover_WhenABreakFollowsASession_ForEndsAt()
    {
        RoundRobinBreak snack = RoundRobinBreak.Create(_event.Id, _roundRobin.Id, afterSession: 2, minutes: 30);

        Assert.Equal(Morning.AddMinutes(175 + 25), _roundRobin.EndsAt([snack]));
    }

    [Fact]
    public async Task EndEarlier_WhenABreakIsShorterThanTheChangeover_ForEndsAt()
    {
        RoundRobin tenMinuteChangeover = await _factory.CreateRoundRobinAsync(
            _event.Id, (await _factory.CreateTabAsync(_event.Id)).Id, changeoverMinutes: 10);
        RoundRobinBreak quick = RoundRobinBreak.Create(_event.Id, tenMinuteChangeover.Id, afterSession: 1, minutes: 5);

        Assert.Equal(Morning.AddMinutes(160 + 30), tenMinuteChangeover.EndsAt([]));
        Assert.Equal(Morning.AddMinutes(160 + 25), tenMinuteChangeover.EndsAt([quick]));
    }

    [Fact]
    public void IgnoreABreakAtOrPastTheLastSession_ForEndsAt()
    {
        RoundRobinBreak last = RoundRobinBreak.Create(_event.Id, _roundRobin.Id, afterSession: 4, minutes: 60);

        Assert.Equal(Morning.AddMinutes(175), _roundRobin.EndsAt([last]));
    }

    [Fact]
    public void SumEveryBreak_WhenSeveralGapsHaveOne_ForEndsAt()
    {
        RoundRobinBreak[] breaks =
        [
            RoundRobinBreak.Create(_event.Id, _roundRobin.Id, afterSession: 1, minutes: 10),
            RoundRobinBreak.Create(_event.Id, _roundRobin.Id, afterSession: 3, minutes: 20)
        ];

        Assert.Equal(Morning.AddMinutes(160 + 10 + 5 + 20), _roundRobin.EndsAt(breaks));
    }
}
