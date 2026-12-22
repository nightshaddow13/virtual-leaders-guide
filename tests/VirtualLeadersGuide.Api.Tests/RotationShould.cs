using VirtualLeadersGuide.Api.RoundRobins;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>Pure coverage of <see cref="Rotation"/> (VLG1-7-11, #155; ADR-0086): #144's algorithm and the Session times.</remarks>
public class RotationShould
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    [Fact]
    public void GiveEachGroupTheNextStationEachSession_WhenGroupsOutnumberStations_ForCompute()
    {
        IReadOnlyList<IReadOnlyList<Guid?>> grid = Rotation.Compute([A, B, C], groupCount: 4, sessionCount: 4);

        Assert.Equal<Guid?>([A, B, C, null], grid[0]);
        Assert.Equal<Guid?>([B, C, null, A], grid[1]);
        Assert.Equal<Guid?>([C, null, A, B], grid[2]);
        Assert.Equal<Guid?>([null, A, B, C], grid[3]);
    }

    [Fact]
    public void NeverSendTwoGroupsToOneStationInASession_ForCompute()
    {
        IReadOnlyList<IReadOnlyList<Guid?>> grid = Rotation.Compute([A, B, C], groupCount: 4, sessionCount: 6);

        for (int session = 0; session < 6; session++)
        {
            Guid?[] column = [.. grid.Select(row => row[session]).Where(cell => cell is not null)];
            Assert.Equal(column.Length, column.Distinct().Count());
        }
    }

    [Fact]
    public void LeaveEveryGroupAStationEverySession_WhenStationsOutnumberGroups_ForCompute()
    {
        IReadOnlyList<IReadOnlyList<Guid?>> grid = Rotation.Compute([A, B, C], groupCount: 2, sessionCount: 3);

        Assert.Equal<Guid?>([A, B, C], grid[0]);
        Assert.Equal<Guid?>([B, C, A], grid[1]);
    }

    [Fact]
    public void RepeatTheCycle_WhenSessionsExceedTheCycleLength_ForCompute()
    {
        IReadOnlyList<IReadOnlyList<Guid?>> grid = Rotation.Compute([A, B], groupCount: 2, sessionCount: 5);

        Assert.Equal<Guid?>([A, B, A, B, A], grid[0]);
    }

    [Fact]
    public void GiveEveryCellFreeTime_WhenThereAreNoStations_ForCompute()
    {
        IReadOnlyList<IReadOnlyList<Guid?>> grid = Rotation.Compute([], groupCount: 2, sessionCount: 3);

        Assert.All(grid, row => Assert.Equal<Guid?>([null, null, null], row));
    }

    [Fact]
    public void ReturnNoRows_WhenThereAreNoGroups_ForCompute() =>
        Assert.Empty(Rotation.Compute([A, B], groupCount: 0, sessionCount: 3));

    [Fact]
    public void StartEachSessionAfterTheChangeover_ForSessions()
    {
        var startsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

        IReadOnlyList<GridSession> sessions = Rotation.Sessions(startsAt, sessionMinutes: 40, changeoverMinutes: 5, sessionCount: 3);

        Assert.Equal([1, 2, 3], sessions.Select(s => s.Number));
        Assert.Equal([startsAt, startsAt.AddMinutes(45), startsAt.AddMinutes(90)], sessions.Select(s => s.StartsAt));
        Assert.Equal(startsAt.AddMinutes(130), sessions[^1].EndsAt);
    }

    [Fact]
    public void LetABreakReplaceTheChangeoverAtItsGap_ForSessions()
    {
        var startsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);
        RoundRobinBreak snack = RoundRobinBreak.Create(Guid.NewGuid(), Guid.NewGuid(), afterSession: 2, minutes: 30);

        IReadOnlyList<GridSession> sessions = Rotation.Sessions(startsAt, 40, 5, 4, [snack]);

        Assert.Equal(
            [startsAt, startsAt.AddMinutes(45), startsAt.AddMinutes(115), startsAt.AddMinutes(160)],
            sessions.Select(s => s.StartsAt));
    }
}
