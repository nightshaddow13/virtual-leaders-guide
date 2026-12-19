using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

public class RoundRobinFormModelShould
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly DateTime Nine = new(2026, 6, 13, 9, 0, 0, DateTimeKind.Unspecified);

    private static RoundRobinFormModel Valid() => new() { StartsAtLocal = Nine };

    [Fact]
    public void HoldTheWireframesDefaults_WhenNew()
    {
        var model = new RoundRobinFormModel();

        Assert.Equal((4, 40, 5), (model.SessionCount, model.SessionMinutes, model.ChangeoverMinutes));
    }

    [Fact]
    public void FindNothingWrong_WhenEveryValueIsGoodAndTheEventHasNoDates_ForValidate() =>
        Assert.Empty(Valid().Validate(null, null, Utc));

    [Fact]
    public void AskForAStart_WhenNoneIsSet_ForValidate()
    {
        var model = new RoundRobinFormModel();

        Assert.Contains(model.Validate(null, null, Utc), e => e.Field == "startsAt");
    }

    [Theory]
    [InlineData(0, 40, 5, "sessionCount")]
    [InlineData(7, 40, 5, "sessionCount")]
    [InlineData(4, 4, 5, "sessionMinutes")]
    [InlineData(4, 241, 5, "sessionMinutes")]
    [InlineData(4, 40, -1, "changeoverMinutes")]
    [InlineData(4, 40, 61, "changeoverMinutes")]
    public void FlagTheOutOfRangeField_ForValidate(int count, int minutes, int changeover, string field)
    {
        RoundRobinFormModel model = Valid();
        model.SessionCount = count;
        model.SessionMinutes = minutes;
        model.ChangeoverMinutes = changeover;

        Assert.Equal(field, Assert.Single(model.Validate(null, null, Utc)).Field);
    }

    [Theory]
    [InlineData(1, 5, 0)]
    [InlineData(6, 240, 60)]
    public void AcceptTheLimits_ForValidate(int count, int minutes, int changeover)
    {
        RoundRobinFormModel model = Valid();
        model.SessionCount = count;
        model.SessionMinutes = minutes;
        model.ChangeoverMinutes = changeover;

        Assert.Empty(model.Validate(null, null, Utc));
    }

    [Fact]
    public void FlagANameOverTheLimit_ForValidate()
    {
        RoundRobinFormModel model = Valid();
        model.Name = new string('x', RoundRobinLimits.MaxNameLength + 1);

        Assert.Equal("name", Assert.Single(model.Validate(null, null, Utc)).Field);
    }

    [Fact]
    public void FlagARunThatEndsAfterTheEvent_AndSayWhen_ForValidate()
    {
        // 4 x 40 + 3 x 5 = 175 minutes, from 9:00 to 11:55; the Event ends at 11:00.
        FormError error = Assert.Single(Valid().Validate(null, new DateTimeOffset(2026, 6, 13, 11, 0, 0, TimeSpan.Zero), Utc));

        Assert.Equal("startsAt", error.Field);
        Assert.Equal(
            "4 sessions would end at Jun 13, 11:55 AM, after the Event ends (Jun 13, 11:00 AM). Start earlier or run fewer sessions.",
            error.Message);
    }

    [Fact]
    public void AcceptARunThatEndsExactlyWhenTheEventDoes_ForValidate() =>
        Assert.Empty(Valid().Validate(null, new DateTimeOffset(2026, 6, 13, 11, 55, 0, TimeSpan.Zero), Utc));

    [Fact]
    public void FlagAStartBeforeTheEvent_ForValidate()
    {
        FormError error = Assert.Single(Valid().Validate(new DateTimeOffset(2026, 6, 13, 9, 1, 0, TimeSpan.Zero), null, Utc));

        Assert.Equal("startsAt", error.Field);
        Assert.StartsWith("The first session can't start before the Event does", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CheckTheEventsEndInTheViewersZone_ForValidate()
    {
        TimeZoneInfo chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        RoundRobinFormModel model = Valid();

        // 9:00 local is 14:00 UTC; the last session ends 16:55 UTC, so an Event ending 16:55 UTC fits.
        Assert.Empty(model.Validate(null, new DateTimeOffset(2026, 6, 13, 16, 55, 0, TimeSpan.Zero), chicago));
        Assert.Single(model.Validate(null, new DateTimeOffset(2026, 6, 13, 16, 54, 0, TimeSpan.Zero), chicago));
    }

    [Theory]
    [InlineData(-5, 1)]
    [InlineData(0, 1)]
    [InlineData(3, 3)]
    [InlineData(6, 6)]
    [InlineData(7, 6)]
    [InlineData(99, 6)]
    public void PinATypedSessionCountIntoRange_ForClampSessionCount(int typed, int expected) =>
        Assert.Equal(expected, RoundRobinFormModel.ClampSessionCount(typed));

    [Fact]
    public void ComputeSessionsOnlyOnceAValidStartIsSet_ForSlots()
    {
        Assert.Empty(new RoundRobinFormModel().Slots(Utc));
        Assert.Equal(4, Valid().Slots(Utc).Count);
    }

    [Fact]
    public void ComputeNoSessions_WhenATimingNumberIsOutOfRange_ForSlots()
    {
        RoundRobinFormModel model = Valid();
        model.SessionMinutes = 0;

        Assert.Empty(model.Slots(Utc));
    }

    [Fact]
    public void HoldTheStoredValuesWithTheStartAsTheViewersWallClock_ForFrom()
    {
        var stored = new RoundRobinDto
        {
            Id = Guid.NewGuid(), TabId = Guid.NewGuid(), Name = "Saturday",
            StartsAt = new DateTimeOffset(2026, 6, 13, 14, 0, 0, TimeSpan.Zero), SessionMinutes = 30, ChangeoverMinutes = 10, SessionCount = 3
        };
        TimeZoneInfo chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

        RoundRobinFormModel model = RoundRobinFormModel.From(stored, chicago);

        Assert.Equal(("Saturday", Nine, 3, 30, 10), (model.Name, model.StartsAtLocal, model.SessionCount, model.SessionMinutes, model.ChangeoverMinutes));
    }
}
