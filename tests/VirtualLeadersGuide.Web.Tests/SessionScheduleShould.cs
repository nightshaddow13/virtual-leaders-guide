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

    private static RoundRobinDto Saved(int sessionCount = 4) => new()
    {
        Id = Guid.NewGuid(), TabId = Guid.NewGuid(), StartsAt = Nine, SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = sessionCount
    };

    [Fact]
    public void NameTheOneRemovedSessionAndItsStart_ForReductionWarning() =>
        Assert.Equal(
            "Going from 4 sessions to 3 removes Session 4 (11:15) from the rotation.",
            SessionSchedule.ReductionWarning(Saved(), 3, TimeZoneInfo.Utc));

    [Fact]
    public void NameTheRangeOfRemovedSessionsAndTheFirstStart_ForReductionWarning() =>
        Assert.Equal(
            "Going from 4 sessions to 2 removes Sessions 3–4 (from 10:30) from the rotation.",
            SessionSchedule.ReductionWarning(Saved(), 2, TimeZoneInfo.Utc));

    [Fact]
    public void SaySessionInTheSingular_WhenOneRemains_ForReductionWarning() =>
        Assert.Equal(
            "Going from 2 sessions to 1 session removes Session 2 (9:45) from the rotation.",
            SessionSchedule.ReductionWarning(Saved(2), 1, TimeZoneInfo.Utc));

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void ReturnNothing_WhenTheCountIsNotLower_ForReductionWarning(int newCount) =>
        Assert.Null(SessionSchedule.ReductionWarning(Saved(), newCount, TimeZoneInfo.Utc));

    [Fact]
    public void ReadTheStartInTheViewersZone_ForReductionWarning()
    {
        TimeZoneInfo chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

        Assert.Equal(
            "Going from 4 sessions to 3 removes Session 4 (6:15) from the rotation.",
            SessionSchedule.ReductionWarning(Saved(), 3, chicago));
    }

    // --- Breaks (P7-18, #247; ADR-0085) ---

    private static BreakGap Snack(int after = 2, int minutes = 30) => new(after, minutes, "Snack break");

    [Fact]
    public void ReplaceTheChangeoverWithTheBreak_ForSlots()
    {
        IReadOnlyList<SessionSlot> slots = SessionSchedule.Slots(Nine, 40, 5, 4, [Snack()]);

        Assert.Equal(
            [Nine, Nine.AddMinutes(45), Nine.AddMinutes(115), Nine.AddMinutes(160)],
            slots.Select(s => s.Start));
    }

    [Fact]
    public void IgnoreABreakAtOrPastTheLastSession_ForSlots()
    {
        Assert.Equal(
            SessionSchedule.Slots(Nine, 40, 5, 4),
            SessionSchedule.Slots(Nine, 40, 5, 4, [new BreakGap(4, 60, null), new BreakGap(9, 60, null)]));
    }

    [Fact]
    public void EndWhenTheLastSessionDoes_WithBreaksCounted_ForEndsAt()
    {
        Assert.Equal(Nine.AddMinutes(175 + 25), SessionSchedule.EndsAt(Nine, 40, 5, 4, [Snack()]));
        Assert.Equal(Nine.AddMinutes(175 - 5 + 5), SessionSchedule.EndsAt(Nine, 40, 5, 4, [new BreakGap(1, 5, null)]));
    }

    [Fact]
    public void ShortenTheDay_WhenABreakIsShorterThanTheChangeover_ForEndsAt() =>
        Assert.Equal(Nine.AddMinutes(160 + 30 - 5), SessionSchedule.EndsAt(Nine, 40, 10, 4, [new BreakGap(1, 5, null)]));

    [Fact]
    public void PutEachBreakBetweenItsSessions_ForTimeline()
    {
        IReadOnlyList<SessionSlot> slots = SessionSchedule.Slots(Nine, 40, 5, 4, [Snack()]);

        IReadOnlyList<TimelineItem> items = SessionSchedule.Timeline(slots, [Snack()]);

        Assert.Equal(
            ["1", "2", "Snack break", "3", "4"],
            items.Select(i => i.Label));
        Assert.Equal([false, false, true, false, false], items.Select(i => i.IsBreak));
        Assert.Equal("10:25–10:55", SessionSchedule.Range(items[2].Span, TimeZoneInfo.Utc));
    }

    [Fact]
    public void CallABlankLabelBreak_ForTimeline() =>
        Assert.Equal(
            "Break",
            SessionSchedule.Timeline(SessionSchedule.Slots(Nine, 40, 5, 2, [new BreakGap(1, 15, "  ")]), [new BreakGap(1, 15, "  ")])[1].Label);

    [Fact]
    public void LeaveOutABreakAfterTheLastSession_ForTimeline() =>
        Assert.DoesNotContain(
            SessionSchedule.Timeline(SessionSchedule.Slots(Nine, 40, 5, 2), [new BreakGap(2, 15, null)]),
            item => item.IsBreak);

    [Fact]
    public void SayHowMuchLaterItRuns_WhenBreaksAddTime_ForRunsLine()
    {
        IReadOnlyList<SessionSlot> slots = SessionSchedule.Slots(Nine, 40, 5, 4, [Snack()]);

        Assert.Equal(
            "Runs 9:00 AM – 12:20 PM (was 11:55 AM without the break).",
            SessionSchedule.RunsLine(slots, TimeZoneInfo.Utc, Nine.AddMinutes(175), 1));
        Assert.Equal(
            "Runs 9:00 AM – 12:20 PM (was 11:55 AM without the breaks).",
            SessionSchedule.RunsLine(slots, TimeZoneInfo.Utc, Nine.AddMinutes(175), 2));
    }

    [Fact]
    public void SayNothingMore_WhenTheEndIsUnchanged_ForRunsLine() =>
        Assert.Equal(
            "Runs 9:00 – 11:55 AM.",
            SessionSchedule.RunsLine(SessionSchedule.Slots(Nine, 40, 5, 4, [new BreakGap(1, 5, null)]), TimeZoneInfo.Utc, Nine.AddMinutes(175), 1));

    [Fact]
    public void NameEachBreakAfterTheSpan_ForTimingLine()
    {
        var roundRobin = new RoundRobinDto
        {
            Id = Guid.NewGuid(), TabId = Guid.NewGuid(), StartsAt = Nine, SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
        };

        Assert.Equal(
            "4 SESSIONS · 40 MIN + 5 MIN CHANGEOVER · 9:00 AM – 12:20 PM · SNACK BREAK 10:25–10:55",
            SessionSchedule.TimingLine(roundRobin, TimeZoneInfo.Utc, [Snack()]));
    }

    [Fact]
    public void SayWhichBreakGoesToo_ForReductionWarning() =>
        Assert.Equal(
            "Going from 4 sessions to 2 removes Sessions 3–4 (from 10:55) from the rotation. The snack break after Session 2 goes with it.",
            SessionSchedule.ReductionWarning(Saved(), 2, TimeZoneInfo.Utc, [Snack()]));

    [Fact]
    public void SayNothingAboutABreakThatStays_ForReductionWarning() =>
        Assert.Equal(
            "Going from 4 sessions to 3 removes Session 4 (11:40) from the rotation.",
            SessionSchedule.ReductionWarning(Saved(), 3, TimeZoneInfo.Utc, [Snack(1, 30)]));
}
