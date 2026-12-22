using VirtualLeadersGuide.Contracts;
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

    // --- Breaks (P7-18, #247; ADR-0085) ---

    [Fact]
    public void PutANewBreakInTheFirstFreeGap_ForAddBreak()
    {
        RoundRobinFormModel model = Valid();

        BreakRow? first = model.AddBreak();
        BreakRow? second = model.AddBreak();

        Assert.Equal((1, 2), (first!.AfterSession, second!.AfterSession));
        Assert.Equal(RoundRobinLimits.DefaultBreakMinutes, first.Minutes);
    }

    [Fact]
    public void RefuseABreak_WhenThereIsOnlyOneSession_ForAddBreak()
    {
        var model = new RoundRobinFormModel { StartsAtLocal = Nine, SessionCount = 1 };

        Assert.False(model.CanAddBreak);
        Assert.Null(model.AddBreak());
    }

    [Fact]
    public void RefuseABreak_WhenEveryGapHasOne_ForAddBreak()
    {
        var model = new RoundRobinFormModel { StartsAtLocal = Nine, SessionCount = 3 };
        model.AddBreak();
        model.AddBreak();

        Assert.False(model.CanAddBreak);
    }

    [Fact]
    public void ListSavedBreaksFirstInSessionOrder_ForFrom()
    {
        var roundRobin = new RoundRobinDto
        {
            Id = Guid.NewGuid(), TabId = Guid.NewGuid(), StartsAt = new DateTimeOffset(Nine, TimeSpan.Zero), SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
        };
        RoundRobinBreakDto Break(int after) => new() { Id = Guid.NewGuid(), RoundRobinId = roundRobin.Id, AfterSession = after, Minutes = 20 };

        RoundRobinFormModel model = RoundRobinFormModel.From(roundRobin, Utc, [Break(3), Break(1)]);

        Assert.Equal([1, 3], model.Breaks.Select(b => b.AfterSession));
        Assert.All(model.Breaks, b => Assert.True(b.IsSaved));
    }

    [Fact]
    public void ShiftTheSessionsAndAddATimelineLine_WhenABreakIsAdded_ForSlots()
    {
        RoundRobinFormModel model = Valid();
        model.AddBreak()!.AfterSession = 2;

        Assert.Equal(new DateTimeOffset(Nine, TimeSpan.Zero).AddMinutes(85 + 30), model.Slots(Utc)[2].Start);
        Assert.Equal(5, model.Timeline(Utc).Count);
        Assert.Equal(new DateTimeOffset(Nine, TimeSpan.Zero).AddMinutes(175), model.EndWithoutBreaks(Utc));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(5)]
    public void FlagASessionWithNoNextOne_ForValidate(int afterSession)
    {
        RoundRobinFormModel model = Valid();
        model.AddBreak()!.AfterSession = afterSession;

        Assert.Contains(model.Validate(null, null, Utc), e => e.Field == BreakRow.ErrorKey(0, "afterSession"));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(121)]
    public void FlagALengthOutOfRange_ForValidate(int minutes)
    {
        RoundRobinFormModel model = Valid();
        model.AddBreak()!.Minutes = minutes;

        Assert.Contains(model.Validate(null, null, Utc), e => e.Field == BreakRow.ErrorKey(0, "minutes"));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(120)]
    public void AcceptABreakLengthAtTheLimits_ForValidate(int minutes)
    {
        RoundRobinFormModel model = Valid();
        model.AddBreak()!.Minutes = minutes;

        Assert.Empty(model.Validate(null, null, Utc));
    }

    [Fact]
    public void FlagALabelOverTheLimit_ForValidate()
    {
        RoundRobinFormModel model = Valid();
        model.AddBreak()!.Label = new string('x', RoundRobinBreakLimits.MaxLabelLength + 1);

        Assert.Contains(model.Validate(null, null, Utc), e => e.Field == BreakRow.ErrorKey(0, "label"));
    }

    [Fact]
    public void FlagTheSecondRowForTheSameGap_ForValidate()
    {
        RoundRobinFormModel model = Valid();
        model.AddBreak();
        model.AddBreak()!.AfterSession = 1;

        FormError error = Assert.Single(model.Validate(null, null, Utc), e => e.Field == BreakRow.ErrorKey(1, "afterSession"));
        Assert.Equal("There's already a break after Session 1. Pick another session or lengthen that one.", error.Message);
    }

    [Fact]
    public void CountTheBreaksWhenCheckingTheFit_ForValidate()
    {
        RoundRobinFormModel model = Valid();
        model.AddBreak();
        DateTimeOffset eventEnd = new DateTimeOffset(Nine, TimeSpan.Zero).AddMinutes(175 + 24);

        FormError error = Assert.Single(model.Validate(null, eventEnd, Utc), e => e.Field == "startsAt");
        Assert.Contains("4 sessions and 1 break would end at", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NeverRecheckASavedRow_ForValidate()
    {
        var roundRobin = new RoundRobinDto
        {
            Id = Guid.NewGuid(), TabId = Guid.NewGuid(), StartsAt = new DateTimeOffset(Nine, TimeSpan.Zero), SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
        };
        RoundRobinFormModel model = RoundRobinFormModel.From(
            roundRobin, Utc, [new RoundRobinBreakDto { Id = Guid.NewGuid(), RoundRobinId = roundRobin.Id, AfterSession = 3, Minutes = 30 }]);
        model.SessionCount = 2;

        Assert.Empty(model.Validate(null, null, Utc));
        Assert.Empty(model.ActiveGaps());
        Assert.Empty(model.UnsavedBreaks());
    }

    // --- Editing and removing saved Breaks (VLG-1-7-19, #248; ADR-0085's amendment) ---

    private static RoundRobinFormModel WithSavedBreaks(params (int After, int Minutes, string? Label)[] saved)
    {
        var roundRobin = new RoundRobinDto
        {
            Id = Guid.NewGuid(), TabId = Guid.NewGuid(), StartsAt = new DateTimeOffset(Nine, TimeSpan.Zero), SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
        };
        return RoundRobinFormModel.From(
            roundRobin, Utc,
            [.. saved.Select(s => new RoundRobinBreakDto { Id = Guid.NewGuid(), RoundRobinId = roundRobin.Id, AfterSession = s.After, Minutes = s.Minutes, Label = s.Label })]);
    }

    [Fact]
    public void ReadAFreshlyLoadedBreakAsUnchanged_ForIsChanged()
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, "Snack"));

        Assert.False(model.Breaks[0].IsChanged);
        Assert.Empty(model.ChangedBreaks());
    }

    [Theory]
    [InlineData(3, 30, "Snack")]
    [InlineData(2, 45, "Snack")]
    [InlineData(2, 30, "Lunch")]
    [InlineData(2, 30, null)]
    public void ReadAnyDifferentSessionLengthOrLabelAsChanged_ForIsChanged(int after, int minutes, string? label)
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, "Snack"));
        BreakRow row = model.Breaks[0];

        (row.AfterSession, row.Minutes, row.Label) = (after, minutes, label);

        Assert.True(row.IsChanged);
        Assert.Equal([row], model.ChangedBreaks());
    }

    [Theory]
    [InlineData("  Snack ")]
    [InlineData("Snack")]
    public void IgnoreWhitespaceAroundTheLabel_ForIsChanged(string label)
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, "Snack"));

        model.Breaks[0].Label = label;

        Assert.False(model.Breaks[0].IsChanged);
    }

    [Fact]
    public void ReadABlankLabelAsNone_ForIsChanged()
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, null));

        model.Breaks[0].Label = "  ";

        Assert.False(model.Breaks[0].IsChanged);
    }

    [Fact]
    public void RememberASavedRowAndFreeItsGap_ForRemoveBreak()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null));
        BreakRow row = model.Breaks[0];

        model.RemoveBreak(row);

        Assert.Empty(model.Breaks);
        Assert.Equal([row], model.RemovedBreaks);
        Assert.Equal(1, model.FirstFreeGap());
        Assert.Equal([(1, 20)], model.StoredGaps().Select(g => (g.AfterSession, g.Minutes)));
    }

    [Fact]
    public void ForgetAnUnsavedRowWithoutRemembering_ForRemoveBreak()
    {
        RoundRobinFormModel model = Valid();
        BreakRow row = model.AddBreak()!;

        model.RemoveBreak(row);

        Assert.Empty(model.Breaks);
        Assert.Empty(model.RemovedBreaks);
    }

    [Fact]
    public void ExplainTheDuplicate_WhenASavedBreakIsMovedOntoAnother_ForValidate()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null), (2, 30, null));
        model.Breaks[0].AfterSession = 2;

        IReadOnlyList<FormError> errors = model.Validate(null, null, Utc);

        Assert.Equal(["break1.afterSession"], errors.Select(e => e.Field));
        Assert.Contains("already a break after Session 2", errors[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AllowAMoveOntoTheGapAnotherBreakLeaves_ForValidate()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null), (2, 30, null));
        model.Breaks[1].AfterSession = 3;
        model.Breaks[0].AfterSession = 2;

        Assert.Empty(model.Validate(null, null, Utc));
    }

    [Fact]
    public void RefuseTwoBreaksSwappingPlacesOnceOnTheLaterRow_ForValidate()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null), (2, 30, null));
        model.Breaks[0].AfterSession = 2;
        model.Breaks[1].AfterSession = 1;

        IReadOnlyList<FormError> errors = model.Validate(null, null, Utc);

        Assert.Equal(["break1.afterSession"], errors.Select(e => e.Field));
        Assert.Contains("can't swap places", errors[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefuseAThreeWayRotationOnce_ForValidate()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null), (2, 30, null), (3, 10, null));
        model.Breaks[0].AfterSession = 2;
        model.Breaks[1].AfterSession = 3;
        model.Breaks[2].AfterSession = 1;

        IReadOnlyList<FormError> errors = model.Validate(null, null, Utc);

        Assert.Equal(["break2.afterSession"], errors.Select(e => e.Field));
    }

    [Fact]
    public void CheckASavedRowsLengthAndLabel_ForValidate()
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, null));
        model.Breaks[0].Minutes = 3;
        model.Breaks[0].Label = new string('x', RoundRobinBreakLimits.MaxLabelLength + 1);

        Assert.Equal(["break0.minutes", "break0.label"], model.Validate(null, null, Utc).Select(e => e.Field));
    }

    [Fact]
    public void SkipASavedRowTheLoweredCountLeavesBehind_ForValidate()
    {
        RoundRobinFormModel model = WithSavedBreaks((3, 30, null));
        model.SessionCount = 3;
        model.Breaks[0].Minutes = 3;

        Assert.True(model.GoesWithRemovedSession(model.Breaks[0]));
        Assert.Empty(model.Validate(null, null, Utc));
        Assert.Empty(model.ChangedBreaks());
        Assert.Empty(model.ActiveGaps());
    }

    [Fact]
    public void SendAShorteningBeforeTheTimingAndALengtheningAfter_ForOrderedChanges()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null), (2, 30, null));
        model.Breaks[0].Minutes = 10;
        model.Breaks[1].Minutes = 45;

        (IReadOnlyList<BreakRow> before, IReadOnlyList<BreakRow> after) = model.OrderedChanges(4);

        Assert.Equal([model.Breaks[0]], before);
        Assert.Equal([model.Breaks[1]], after);
    }

    [Fact]
    public void SendALabelOnlyChangeBeforeTheTiming_ForOrderedChanges()
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, "Snack"));
        model.Breaks[0].Label = "Lunch";

        (IReadOnlyList<BreakRow> before, IReadOnlyList<BreakRow> after) = model.OrderedChanges(4);

        Assert.Equal([model.Breaks[0]], before);
        Assert.Empty(after);
    }

    [Fact]
    public void SendAMoveOntoASessionTheTimingCreatesAfterTheTiming_ForOrderedChanges()
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, null));
        model.SessionCount = 5;
        model.Breaks[0].AfterSession = 4;

        (IReadOnlyList<BreakRow> before, IReadOnlyList<BreakRow> after) = model.OrderedChanges(4);

        Assert.Empty(before);
        Assert.Equal([model.Breaks[0]], after);
    }

    [Fact]
    public void SendTheBreakThatLeavesAGapBeforeTheOneMovingOntoIt_ForOrderedChanges()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null), (2, 30, null));
        model.Breaks[1].AfterSession = 3;
        model.Breaks[0].AfterSession = 2;

        (IReadOnlyList<BreakRow> before, _) = model.OrderedChanges(4);

        Assert.Equal([model.Breaks[1], model.Breaks[0]], before);
    }

    [Fact]
    public void HoldABreakBackWithTheOneItWaitsOn_ForOrderedChanges()
    {
        RoundRobinFormModel model = WithSavedBreaks((1, 20, null), (2, 30, null));
        model.Breaks[1].AfterSession = 3;
        model.Breaks[1].Minutes = 60;
        model.Breaks[0].AfterSession = 2;

        (IReadOnlyList<BreakRow> before, IReadOnlyList<BreakRow> after) = model.OrderedChanges(4);

        Assert.Empty(before);
        Assert.Equal([model.Breaks[1], model.Breaks[0]], after);
    }

    [Fact]
    public void UpdateWhatIsStoredOnceAWriteLands_ForMarkSaved()
    {
        RoundRobinFormModel model = WithSavedBreaks((2, 30, "Snack"));
        BreakRow row = model.Breaks[0];
        row.Minutes = 45;

        row.MarkSaved(row.SavedId!.Value);

        Assert.False(row.IsChanged);
        Assert.Equal(new BreakGap(2, 45, "Snack"), row.ToSavedGap());
    }
}
