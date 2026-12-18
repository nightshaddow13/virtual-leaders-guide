using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

public class RoundRobinDefaultsShould
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    /// <summary>The instant of <paramref name="hour"/>:<paramref name="minute"/> Chicago time on the given June 2026 day.</summary>
    private static DateTimeOffset Local(int day, int hour = 8, int minute = 0) =>
        new(new DateTime(2026, 6, day, hour, minute, 0, DateTimeKind.Unspecified), Chicago.GetUtcOffset(new DateTime(2026, 6, day, hour, minute, 0)));

    [Fact]
    public void ReturnNothing_WhenTheEventHasNoStart_ForFirstSessionStart() =>
        Assert.Null(RoundRobinDefaults.FirstSessionStart(null, null, Chicago));

    [Fact]
    public void StartDayTwoAtNine_WhenTheEventSpansThreeDays_ForFirstSessionStart() =>
        Assert.Equal(new DateTime(2026, 6, 13, 9, 0, 0), RoundRobinDefaults.FirstSessionStart(Local(12, 17), Local(14, 14), Chicago));

    [Fact]
    public void StartDayTwoAtNine_WhenTheEventSpansMoreThanThreeDays_ForFirstSessionStart() =>
        Assert.Equal(new DateTime(2026, 6, 13, 9, 0, 0), RoundRobinDefaults.FirstSessionStart(Local(12, 17), Local(16, 14), Chicago));

    [Theory]
    [InlineData(12)]
    [InlineData(13)]
    public void StartDayOneAtNine_WhenTheEventSpansOneOrTwoDays_ForFirstSessionStart(int endDay) =>
        Assert.Equal(new DateTime(2026, 6, 12, 9, 0, 0), RoundRobinDefaults.FirstSessionStart(Local(12, 7), Local(endDay, 15), Chicago));

    [Fact]
    public void StartDayOneAtNine_WhenTheEventHasNoEnd_ForFirstSessionStart() =>
        Assert.Equal(new DateTime(2026, 6, 12, 9, 0, 0), RoundRobinDefaults.FirstSessionStart(Local(12, 7), null, Chicago));

    [Fact]
    public void NeverStartBeforeTheEvent_WhenNineOnTheChosenDayIsEarlier_ForFirstSessionStart() =>
        Assert.Equal(new DateTime(2026, 6, 12, 10, 30, 0), RoundRobinDefaults.FirstSessionStart(Local(12, 10, 30), Local(12, 16), Chicago));

    [Fact]
    public void CountDaysAsCalendarDatesInTheViewersZone_ForFirstSessionStart()
    {
        // 11 PM Friday to 1 AM Sunday local: only 27 hours, but it touches three dates.
        Assert.Equal(new DateTime(2026, 6, 13, 9, 0, 0), RoundRobinDefaults.FirstSessionStart(Local(12, 23), Local(14, 1), Chicago));
    }
}
