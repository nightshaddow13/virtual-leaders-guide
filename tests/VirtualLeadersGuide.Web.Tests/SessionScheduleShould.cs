using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

public class SessionScheduleShould
{
    private static readonly DateTimeOffset Nine = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ComputeEverySessionFromTheStartLengthAndChangeover_ForSlots()
    {
        IReadOnlyList<SessionSlot> slots = SessionSchedule.Slots(Nine, 40, 5, 4);

        Assert.Equal(4, slots.Count);
        Assert.Equal([1, 2, 3, 4], slots.Select(s => s.Number));
        Assert.Equal(["9:00–9:40", "9:45–10:25", "10:30–11:10", "11:15–11:55"], slots.Select(s => SessionSchedule.Range(s, TimeZoneInfo.Utc)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void ReturnNoSessions_WhenTheCountIsNotPositive_ForSlots(int count) =>
        Assert.Empty(SessionSchedule.Slots(Nine, 40, 5, count));

    [Fact]
    public void ReturnWhenTheLastSessionEnds_ForEndsAt() =>
        Assert.Equal(new DateTimeOffset(2026, 6, 13, 11, 55, 0, TimeSpan.Zero), SessionSchedule.EndsAt(Nine, 40, 5, 4));

    [Fact]
    public void AgreeWithTheLastSlot_ForEndsAt()
    {
        IReadOnlyList<SessionSlot> slots = SessionSchedule.Slots(Nine, 25, 10, 6);

        Assert.Equal(slots[^1].End, SessionSchedule.EndsAt(Nine, 25, 10, 6));
    }

    [Theory]
    [InlineData(4, 40, 5, "Runs 9:00 – 11:55 AM.")]
    [InlineData(6, 40, 5, "Runs 9:00 AM – 1:25 PM.")]
    [InlineData(1, 30, 0, "Runs 9:00 – 9:30 AM.")]
    public void DropTheStartsMeridiem_OnlyWhenItMatchesTheEnds_ForRunsLine(int count, int length, int changeover, string expected) =>
        Assert.Equal(expected, SessionSchedule.RunsLine(SessionSchedule.Slots(Nine, length, changeover, count), TimeZoneInfo.Utc));

    [Fact]
    public void ReturnNothing_WhenThereAreNoSessions_ForRunsLine() =>
        Assert.Equal("", SessionSchedule.RunsLine([], TimeZoneInfo.Utc));

    [Fact]
    public void ShowClockTimesInTheViewersZone_ForRange()
    {
        TimeZoneInfo chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        SessionSlot first = SessionSchedule.Slots(new DateTimeOffset(2026, 6, 13, 14, 0, 0, TimeSpan.Zero), 40, 5, 1)[0];

        Assert.Equal("9:00–9:40", SessionSchedule.Range(first, chicago));
    }

    [Theory]
    [InlineData(4, "4 SESSIONS · 40 MIN + 5 MIN CHANGEOVER · 9:00 – 11:55 AM")]
    [InlineData(1, "1 SESSION · 40 MIN + 5 MIN CHANGEOVER · 9:00 – 9:40 AM")]
    public void SummarizeTheTiming_ForTimingLine(int count, string expected)
    {
        var roundRobin = new RoundRobinDto
        {
            Id = Guid.NewGuid(), TabId = Guid.NewGuid(), StartsAt = Nine, SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = count
        };

        Assert.Equal(expected, SessionSchedule.TimingLine(roundRobin, TimeZoneInfo.Utc));
    }

    [Fact]
    public void RoundTripAWallClockReading_ThroughTheViewersZone()
    {
        TimeZoneInfo chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        var wallClock = new DateTime(2026, 6, 13, 9, 0, 0, DateTimeKind.Unspecified);

        DateTimeOffset utc = SessionSchedule.ToUtc(wallClock, chicago);

        Assert.Equal(new DateTimeOffset(2026, 6, 13, 14, 0, 0, TimeSpan.Zero), utc);
        Assert.Equal(wallClock, SessionSchedule.ToWallClock(utc, chicago));
    }

    [Fact]
    public void FormatADateAndTimeInTheViewersZone_ForDateAndTime() =>
        Assert.Equal("Jun 14, 2:00 PM", SessionSchedule.DateAndTime(new DateTimeOffset(2026, 6, 14, 14, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc));
}
