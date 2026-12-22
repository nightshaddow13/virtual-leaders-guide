using System.Net;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>
/// bUnit coverage of <see cref="RoundRobinTimingDialog"/> in create (P7-6, #150) and edit (P7-7, #151) mode against wireframe 7c. Loose JS interop
/// reports no timezone, so every test reads the dialog in UTC (see <c>BrowserTimeZoneAccessor</c>'s remarks).
/// </remarks>
public class RoundRobinTimingDialogShould : BunitContext
{
    private static readonly Guid TabId = Guid.NewGuid();
    private static readonly Guid SubTabId = Guid.NewGuid();
    private static readonly DateTimeOffset EventStart = new(2026, 6, 12, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EventEnd = new(2026, 6, 14, 14, 0, 0, TimeSpan.Zero);

    private static readonly ScreenRow Screen = new(
        ScreenKind.SubTab, "Round Robin", "Day Activities", TabId, SubTabId, ScreenHolds.Activities, 2, 3, null);

    private Task<dynamic?>? _open;

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public RoundRobinTimingDialogShould()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<BrowserTimeZoneAccessor>();
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
    }

    private IRenderedComponent<RoundRobinTimingDialog> RenderDialog(
        HttpMessageHandler? handler = null, DateTimeOffset? eventStart = null, DateTimeOffset? eventEnd = null,
        HttpMessageHandler? breakHandler = null)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinBreakClient(breakHandler ?? StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinClient(handler ?? StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError)));
        var dialogService = Services.GetRequiredService<DialogService>();
        _open = dialogService.OpenAsync("New Round Robin", _ => builder => { });

        return Render<RoundRobinTimingDialog>(parameters => parameters
            .Add(c => c.Screen, Screen)
            .Add(c => c.EventStartsAt, eventStart)
            .Add(c => c.EventEndsAt, eventEnd));
    }

    private static string Value(IRenderedComponent<RoundRobinTimingDialog> cut, string id) => cut.Find($"#{id}").GetAttribute("value") ?? "";

    private static HttpMessageHandler Created(Guid id) => StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.Created, new
    {
        data = new
        {
            type = "roundRobins",
            id = id.ToString(),
            attributes = new { tabId = TabId, subTabId = SubTabId, startsAt = EventStart, sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 }
        }
    });

    private static void Fill(IRenderedComponent<RoundRobinTimingDialog> cut, string start = "2026-06-13T09:00") =>
        cut.Find("#RoundRobinStartsAt").Change(start);

    [Fact]
    public void PrefillTheWireframesDefaults_AndStartDayTwoAtNine_WhenTheEventSpansThreeDays()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        Assert.Equal("2026-06-13T09:00:00", Value(cut, "RoundRobinStartsAt"));
        Assert.Equal("4", Value(cut, "RoundRobinSessionCount"));
        Assert.Equal("40", Value(cut, "RoundRobinSessionMinutes"));
        Assert.Equal("5", Value(cut, "RoundRobinChangeoverMinutes"));
    }

    [Fact]
    public void LeaveTheStartBlankAndAskForIt_WhenTheEventHasNoDates()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog();

        Assert.Equal("", Value(cut, "RoundRobinStartsAt"));
        Assert.Contains("Pick a start time to see the session times.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void PreviewEverySession_AndTheRunsLine()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        string[] slots = [.. cut.FindAll(".rrt-slots li").Select(li => li.TextContent.Trim())];

        Assert.Equal(["1 · 9:00–9:40", "2 · 9:45–10:25", "3 · 10:30–11:10", "4 · 11:15–11:55"], slots);
        Assert.Contains("Runs 9:00 – 11:55 AM.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void RecomputeThePreview_WhenTheSessionLengthChanges()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("#RoundRobinSessionMinutes").Change("30");

        Assert.Equal("1 · 9:00–9:30", cut.Find(".rrt-slots li").TextContent.Trim());
    }

    [Fact]
    public void AddASession_WhenPlusIsClicked_AndDisablePlusAtSix()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("button[aria-label='More sessions']").Click();
        cut.Find("button[aria-label='More sessions']").Click();

        Assert.Equal("6", Value(cut, "RoundRobinSessionCount"));
        Assert.True(cut.Find("button[aria-label='More sessions']").HasAttribute("disabled"));
        Assert.Contains("6 is the most a Round Robin can hold.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void DisableMinusAtOne()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("#RoundRobinSessionCount").Change("1");

        Assert.True(cut.Find("button[aria-label='Fewer sessions']").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("7", "6")]
    [InlineData("40", "6")]
    [InlineData("0", "1")]
    public void SnapATypedSessionCountIntoRange(string typed, string expected)
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("#RoundRobinSessionCount").Change(typed);

        Assert.Equal(expected, Value(cut, "RoundRobinSessionCount"));
    }

    [Fact]
    public void LeaveTheCountAlone_WhenTheTextIsNotANumber()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("#RoundRobinSessionCount").Change("abc");

        Assert.Equal("4", Value(cut, "RoundRobinSessionCount"));
    }

    [Fact]
    public void ExplainARunPastTheEventsEnd_AndNotCallApi_WhenCreateIsSubmitted()
    {
        bool called = false;
        var handler = new StubHttpMessageHandler(_ =>
        {
            called = true;
            return new HttpResponseMessage(HttpStatusCode.Created);
        });
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(handler, EventStart, EventEnd);

        Fill(cut, "2026-06-14T12:00");
        cut.Find("form").Submit();

        Assert.Contains("after the Event ends", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.False(called);
        Assert.False(_open!.IsCompleted);
    }

    [Fact]
    public void ClearTheShownProblem_WhenTheStartIsCorrected()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);
        Fill(cut, "2026-06-14T12:00");
        cut.Find("form").Submit();
        Assert.NotEmpty(cut.FindAll("[role=alert]"));

        Fill(cut);

        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void ClearTheShownProblem_WhenTheSessionCountIsStepped()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);
        Fill(cut, "2026-06-14T12:00");
        cut.Find("form").Submit();

        cut.Find("button[aria-label='Fewer sessions']").Click();

        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void AskForAStart_WhenNoneIsSet_ForCreate()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog();

        cut.Find("form").Submit();

        Assert.Contains(cut.FindAll("[role=alert]"), e => e.TextContent.Contains("start", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CloseWithTheNewId_WhenApiCreatesTheRoundRobin()
    {
        var id = Guid.NewGuid();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(Created(id), EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.True(_open!.IsCompleted);
        Assert.Equal(new RoundRobinCreated(id, 0), (RoundRobinCreated)_open.Result);
    }

    [Fact]
    public void CloseWithNothing_WhenCancelIsClicked()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Cancel").Click();

        Assert.True(_open!.IsCompleted);
        Assert.Null((object?)_open.Result);
    }

    [Fact]
    public void ShowTheServersRefusalOnTheField_WhenApiRespondsWithUnprocessable()
    {
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Too short.", detail = "A session must last at least 5 minutes.", source = new { pointer = "/data/attributes/sessionMinutes" } } }
        });
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(handler, EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.Contains("A session must last at least 5 minutes.", cut.Find("#RoundRobinSessionMinutes").ParentElement!.ParentElement!.TextContent, StringComparison.Ordinal);
        Assert.False(_open!.IsCompleted);
    }

    [Theory]
    [InlineData("slot-has-infopage", "holds an InfoPage")]
    [InlineData("round-robin-exists", "already has a Round Robin")]
    public void ShowAnAlert_WhenApiRespondsWithAConflict(string code, string expected)
    {
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.Conflict, new
        {
            errors = new[] { new { status = "409", code, title = "Resource conflict." } }
        });
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(handler, EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.Contains(expected, cut.Markup, StringComparison.Ordinal);
        Assert.False(_open!.IsCompleted);
    }

    [Fact]
    public void ShowAnAlert_WhenApiIsUnavailable()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")), EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.Contains("Something went wrong creating the Round Robin", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowAnAlert_WhenApiRefusesTheCaller()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden), EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.Contains("don't have permission", cut.Markup, StringComparison.Ordinal);
    }

    private static readonly RoundRobinDto Saved = new()
    {
        Id = Guid.NewGuid(), TabId = TabId, SubTabId = SubTabId, Name = "Saturday",
        StartsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero), SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
    };

    private IRenderedComponent<RoundRobinTimingDialog> RenderEdit(
        HttpMessageHandler? handler = null, IReadOnlyList<RoundRobinBreakDto>? breaks = null, HttpMessageHandler? breakHandler = null)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinBreakClient(breakHandler ?? StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinClient(handler ?? StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError)));
        var dialogService = Services.GetRequiredService<DialogService>();
        _open = dialogService.OpenAsync("Edit name & timing", _ => builder => { });

        return Render<RoundRobinTimingDialog>(parameters => parameters
            .Add(c => c.Existing, Saved)
            .Add(c => c.ExistingBreaks, breaks ?? [])
            .Add(c => c.EventStartsAt, EventStart)
            .Add(c => c.EventEndsAt, EventEnd));
    }

    private static HttpMessageHandler Updated(int sessionCount = 4) => StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new
    {
        data = new
        {
            type = "roundRobins",
            id = Saved.Id.ToString(),
            attributes = new { tabId = TabId, subTabId = SubTabId, name = "Renamed", startsAt = Saved.StartsAt, sessionMinutes = 40, changeoverMinutes = 5, sessionCount }
        }
    });

    [Fact]
    public void PrefillTheStoredValuesIncludingTheName_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit();

        Assert.Equal("Saturday", Value(cut, "RoundRobinName"));
        Assert.Equal("2026-06-13T09:00:00", Value(cut, "RoundRobinStartsAt"));
        Assert.Equal(("4", "40", "5"), (Value(cut, "RoundRobinSessionCount"), Value(cut, "RoundRobinSessionMinutes"), Value(cut, "RoundRobinChangeoverMinutes")));
    }

    [Fact]
    public void ReadSaveTimingAndExplainThatOnlyTheClockTimesMove_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit();

        Assert.Contains(cut.FindAll("button"), b => b.TextContent.Trim() == "Save timing");
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Create Round Robin");
        Assert.Contains("only moves the clock times", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Stations and Groups come next", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadCreateRoundRobinWithNoNoteOrWarning_ForCreate()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        Assert.Contains(cut.FindAll("button"), b => b.TextContent.Trim() == "Create Round Robin");
        Assert.DoesNotContain("only moves the clock times", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".rrt-reduction"));
        Assert.Contains("Stations and Groups come next", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void WarnWhichSessionIsRemoved_WhenTheCountIsLowered_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit();
        Assert.Empty(cut.FindAll(".rrt-reduction"));

        cut.Find("button[aria-label='Fewer sessions']").Click();

        Assert.Contains("Going from 4 sessions to 3 removes Session 4 (11:15) from the rotation.", cut.Find(".rrt-reduction").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void DropTheWarning_WhenTheCountIsRaisedBackToTheStoredOne_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit();
        cut.Find("button[aria-label='Fewer sessions']").Click();

        cut.Find("button[aria-label='More sessions']").Click();

        Assert.Empty(cut.FindAll(".rrt-reduction"));
    }

    [Fact]
    public void WorkTheWarningOutFromTheSavedTimes_WhenTheStartIsChangedToo_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit();
        cut.Find("#RoundRobinSessionCount").Change("2");

        Fill(cut, "2026-06-13T13:00");

        Assert.Contains("removes Sessions 3–4 (from 10:30)", cut.Find(".rrt-reduction").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void CloseWithTheSavedRoundRobin_WhenApiUpdatesIt_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Updated());
        cut.Find("#RoundRobinName").Change("Renamed");

        cut.Find("form").Submit();

        Assert.True(_open!.IsCompleted);
        var saved = Assert.IsType<RoundRobinDto>((object)_open.Result);
        Assert.Equal((Saved.Id, "Renamed"), (saved.Id, saved.Name));
    }

    [Fact]
    public void ExplainARunPastTheEventsEnd_AndNotCallApi_WhenEditIsSubmitted()
    {
        bool called = false;
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(new StubHttpMessageHandler(_ =>
        {
            called = true;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }));

        Fill(cut, "2026-06-14T12:00");
        cut.Find("form").Submit();

        Assert.Contains("after the Event ends", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.False(called);
        Assert.False(_open!.IsCompleted);
    }

    [Fact]
    public void ShowTheServersRefusalOnTheField_WhenApiRespondsWithUnprocessable_ForEdit()
    {
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Too short.", detail = "A session must last at least 5 minutes.", source = new { pointer = "/data/attributes/sessionMinutes" } } }
        });
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(handler);

        cut.Find("form").Submit();

        Assert.Contains("A session must last at least 5 minutes.", cut.Find("#RoundRobinSessionMinutes").ParentElement!.ParentElement!.TextContent, StringComparison.Ordinal);
        Assert.False(_open!.IsCompleted);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "permission to change this Round Robin")]
    [InlineData(HttpStatusCode.NotFound, "This Round Robin was deleted")]
    public void ShowAnAlertAndStayOpen_WhenApiRefusesTheUpdate_ForEdit(HttpStatusCode status, string expected)
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(StubHttpMessageHandler.RespondingWith(status));

        cut.Find("form").Submit();

        Assert.Contains(expected, cut.Markup, StringComparison.Ordinal);
        Assert.False(_open!.IsCompleted);
    }

    [Fact]
    public void ShowAnAlert_WhenApiIsUnavailable_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")));

        cut.Find("form").Submit();

        Assert.Contains("Something went wrong saving the Round Robin", cut.Markup, StringComparison.Ordinal);
    }

    // --- Breaks (P7-18, #247; wireframe 7c) ---

    private static readonly RoundRobinBreakDto SavedSnack = new()
    {
        Id = Guid.NewGuid(), RoundRobinId = Saved.Id, AfterSession = 2, Minutes = 30, Label = "Snack break"
    };

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = System.Net.Http.Json.JsonContent.Create(body) };

    /// <summary>Answers a Round Robin write, then each Break write, logging "METHOD path" as it goes; <paramref name="breakStatus"/> is the Break POST's answer.</summary>
    private static StubHttpMessageHandler Api(List<string> log, Guid roundRobinId, HttpStatusCode breakStatus = HttpStatusCode.Created) =>
        new(request =>
        {
            string path = request.RequestUri!.AbsolutePath;
            log.Add($"{request.Method} {path}");
            if (path == "/api/roundRobinBreaks")
            {
                return breakStatus == HttpStatusCode.Created
                    ? Json(HttpStatusCode.Created, new
                    {
                        data = new { type = "roundRobinBreaks", id = Guid.NewGuid().ToString(), attributes = new { roundRobinId, afterSession = 2, minutes = 30, label = "Snack break" } }
                    })
                    : Json(breakStatus, new { errors = new[] { new { status = "422", title = "Length is out of range.", detail = "A Break lasts 5 to 120 minutes.", source = new { pointer = "/data/attributes/minutes" } } } });
            }

            return request.Method == HttpMethod.Post
                ? Json(HttpStatusCode.Created, new
                {
                    data = new { type = "roundRobins", id = roundRobinId.ToString(), attributes = new { tabId = TabId, subTabId = SubTabId, startsAt = EventStart, sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 } }
                })
                : Json(HttpStatusCode.OK, new
                {
                    data = new { type = "roundRobins", id = roundRobinId.ToString(), attributes = new { tabId = TabId, subTabId = SubTabId, name = "Saturday", startsAt = Saved.StartsAt, sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 } }
                });
        });

    private static void AddBreakRow(IRenderedComponent<RoundRobinTimingDialog> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "+ Add a break").Click();

    [Fact]
    public void ShowNoBreaksAndOfferToAddOne_ForCreate()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        Assert.Contains("Breaks · none", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".rrt-break"));
        Assert.False(cut.FindAll("button").Single(b => b.TextContent.Trim() == "+ Add a break").HasAttribute("disabled"));
    }

    [Fact]
    public void ShiftEveryLaterSessionAndSayHowMuchLater_WhenABreakIsAdded()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        AddBreakRow(cut);
        cut.Find("#Break0After").Change("2");
        cut.Find("#Break0Label").Change("Snack break");

        Assert.Equal(
            ["1 · 9:00–9:40", "2 · 9:45–10:25", "Snack break · 10:25–10:55", "3 · 10:55–11:35", "4 · 11:40–12:20"],
            cut.FindAll(".rrt-slots li").Select(li => li.TextContent.Trim()));
        Assert.Contains("Runs 9:00 AM – 12:20 PM (was 11:55 AM without the break).", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void CallItBreak_WhenTheLabelIsBlank()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        AddBreakRow(cut);

        Assert.Contains(cut.FindAll(".rrt-slots li"), li => li.TextContent.Trim() == "Break · 9:40–10:10");
    }

    [Fact]
    public void PutTheNextBreakInTheFirstFreeGap()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        AddBreakRow(cut);
        AddBreakRow(cut);

        Assert.Equal(("1", "2"), (Value(cut, "Break0After"), Value(cut, "Break1After")));
    }

    [Fact]
    public void DisableAddABreak_WhenEveryGapHasOne_OrThereIsOnlyOneSession()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);
        cut.Find("#RoundRobinSessionCount").Change("2");
        AddBreakRow(cut);

        Assert.True(cut.FindAll("button").Single(b => b.TextContent.Trim() == "+ Add a break").HasAttribute("disabled"));

        cut.Find("#RoundRobinSessionCount").Change("1");
        Assert.True(cut.FindAll("button").Single(b => b.TextContent.Trim() == "+ Add a break").HasAttribute("disabled"));
    }

    [Fact]
    public void DropTheRow_WhenTheRemoveButtonIsClicked()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);
        AddBreakRow(cut);

        cut.Find("button[aria-label='Remove this break']").Click();

        Assert.Empty(cut.FindAll(".rrt-break"));
        Assert.Contains("Breaks · none", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplainTheDuplicateGap_AndNotCallApi_WhenTwoRowsShareASession()
    {
        bool called = false;
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(
            new StubHttpMessageHandler(_ => { called = true; return new HttpResponseMessage(HttpStatusCode.Created); }), EventStart, EventEnd);
        AddBreakRow(cut);
        AddBreakRow(cut);
        cut.Find("#Break1After").Change("1");

        cut.Find("form").Submit();

        Assert.Contains("There's already a break after Session 1. Pick another session or lengthen that one.", cut.Markup, StringComparison.Ordinal);
        Assert.False(called);
    }

    [Fact]
    public void ExplainALengthOutOfRange_AndNotCallApi()
    {
        bool called = false;
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(
            new StubHttpMessageHandler(_ => { called = true; return new HttpResponseMessage(HttpStatusCode.Created); }), EventStart, EventEnd);
        AddBreakRow(cut);
        cut.Find("#Break0Minutes").Change("4");

        cut.Find("form").Submit();

        Assert.Contains("A break lasts 5 to 120 minutes.", cut.Markup, StringComparison.Ordinal);
        Assert.False(called);
    }

    [Fact]
    public void ExplainARunPastTheEventsEnd_WhenABreakPushesTheLastSessionPastIt()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(
            eventStart: EventStart, eventEnd: new DateTimeOffset(2026, 6, 13, 12, 0, 0, TimeSpan.Zero));
        Fill(cut);
        AddBreakRow(cut);

        cut.Find("form").Submit();

        Assert.Contains("4 sessions and 1 break would end at", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void SaveTheRoundRobinThenItsBreaksInSessionOrder_AndCloseWithTheNewId_ForCreate()
    {
        var id = Guid.NewGuid();
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(Api(log, id), EventStart, EventEnd, breakHandler: Api(log, id));
        AddBreakRow(cut);
        AddBreakRow(cut);
        cut.Find("#Break0After").Change("3");

        cut.Find("form").Submit();

        Assert.Equal(["POST /api/roundRobins", "POST /api/roundRobinBreaks", "POST /api/roundRobinBreaks"], log);
        Assert.Equal(new RoundRobinCreated(id, 0), (RoundRobinCreated)_open!.Result);
    }

    [Fact]
    public void CloseAnywayAndCountTheBreaksNotSaved_WhenABreakIsRefusedAfterTheRoundRobinWasCreated()
    {
        var id = Guid.NewGuid();
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderDialog(
            Api(log, id), EventStart, EventEnd, breakHandler: Api(log, id, HttpStatusCode.UnprocessableEntity));
        AddBreakRow(cut);

        cut.Find("form").Submit();

        Assert.Equal(new RoundRobinCreated(id, 1), (RoundRobinCreated)_open!.Result);
    }

    [Fact]
    public void ShowSavedBreaksAsEditableRowsWithARemoveButton_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(breaks: [SavedSnack]);

        Assert.Contains("Breaks · 1", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(("2", "30", "Snack break"), (Value(cut, "Break0After"), Value(cut, "Break0Minutes"), Value(cut, "Break0Label")));
        Assert.False(cut.Find("#Break0After").HasAttribute("disabled"));
        Assert.False(cut.Find("#Break0Minutes").HasAttribute("disabled"));
        Assert.False(cut.Find("#Break0Label").HasAttribute("disabled"));
        Assert.Single(cut.FindAll("button[aria-label='Remove this break']"));
    }

    private static readonly RoundRobinBreakDto SavedFirst = new()
    {
        Id = Guid.NewGuid(), RoundRobinId = Saved.Id, AfterSession = 1, Minutes = 20, Label = "Water"
    };

    private static string BreakPath(RoundRobinBreakDto saved) => $"/api/roundRobinBreaks/{saved.Id}";

    /// <summary>
    /// Answers every write, logging "METHOD path" in the order they arrive: a Break PATCH with the Break as sent
    /// (or <paramref name="breakPatch"/> instead), a Break DELETE with 204, and a Round Robin PATCH with
    /// <paramref name="roundRobinPatch"/> (200 at <paramref name="sessionCount"/> sessions by default).
    /// </summary>
    private static StubHttpMessageHandler Writes(
        List<string> log, int sessionCount = 4, HttpStatusCode? breakPatch = null, HttpStatusCode? roundRobinPatch = null) =>
        new(request =>
        {
            string path = request.RequestUri!.AbsolutePath;
            log.Add($"{request.Method} {path}");
            if (path.StartsWith("/api/roundRobinBreaks/", StringComparison.Ordinal))
            {
                if (request.Method == HttpMethod.Delete)
                {
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

                return breakPatch is { } status && status != HttpStatusCode.OK
                    ? Json(status, new { errors = new[] { new { status = (int)status, title = "No." } } })
                    : new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return roundRobinPatch is { } refused && refused != HttpStatusCode.OK
                ? Json(refused, new { errors = new[] { new { status = (int)refused, title = "Runs past the Event.", detail = "Too long.", source = new { pointer = "/data/attributes/startsAt" } } } })
                : Json(HttpStatusCode.OK, new
                {
                    data = new { type = "roundRobins", id = Saved.Id.ToString(), attributes = new { tabId = TabId, subTabId = SubTabId, name = "Saturday", startsAt = Saved.StartsAt, sessionMinutes = 40, changeoverMinutes = 5, sessionCount } }
                });
        });

    [Fact]
    public void SendNoBreakWrite_WhenASavedBreakIsLeftAlone_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedSnack], Writes(log));

        cut.Find("form").Submit();

        Assert.Equal(["PATCH /api/roundRobins/" + Saved.Id], log);
        Assert.IsType<RoundRobinDto>((object)_open!.Result);
    }

    [Fact]
    public void SendTheLengthenedBreakAfterTheTiming_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedSnack], Writes(log));
        cut.Find("#Break0Minutes").Change("45");

        cut.Find("form").Submit();

        Assert.Equal(["PATCH /api/roundRobins/" + Saved.Id, "PATCH " + BreakPath(SavedSnack)], log);
        Assert.IsType<RoundRobinDto>((object)_open!.Result);
    }

    [Fact]
    public void SendTheShortenedBreakBeforeTheTiming_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedSnack], Writes(log));
        cut.Find("#Break0Minutes").Change("10");
        cut.Find("#Break0Label").Change("");

        cut.Find("form").Submit();

        Assert.Equal(["PATCH " + BreakPath(SavedSnack), "PATCH /api/roundRobins/" + Saved.Id], log);
    }

    [Fact]
    public void DeleteARemovedBreakBeforeTheTiming_AndCloseWithTheSavedRoundRobin_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedSnack], Writes(log));
        cut.Find("button[aria-label='Remove this break']").Click();

        Assert.Contains("Breaks · none", cut.Markup, StringComparison.Ordinal);
        cut.Find("form").Submit();

        Assert.Equal(["DELETE " + BreakPath(SavedSnack), "PATCH /api/roundRobins/" + Saved.Id], log);
        Assert.IsType<RoundRobinDto>((object)_open!.Result);
    }

    [Fact]
    public void SendNothing_WhenARemoveIsCancelled_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedSnack], Writes(log));
        cut.Find("button[aria-label='Remove this break']").Click();

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Cancel").Click();

        Assert.Empty(log);
        Assert.Null(_open!.Result);
    }

    [Fact]
    public void FreeTheRemovedBreaksGap_ForANewBreak_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(breaks: [SavedFirst]);
        cut.Find("button[aria-label='Remove this break']").Click();

        AddBreakRow(cut);

        Assert.Equal("1", Value(cut, "Break0After"));
    }

    [Fact]
    public void SendAChainOfMovesFromTheEndFirst_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedFirst, SavedSnack], Writes(log));
        cut.Find("#Break1After").Change("3");
        cut.Find("#Break0After").Change("2");

        cut.Find("form").Submit();

        Assert.Equal(
            ["PATCH " + BreakPath(SavedSnack), "PATCH " + BreakPath(SavedFirst), "PATCH /api/roundRobins/" + Saved.Id], log);
    }

    [Fact]
    public void SendAMoveOntoANewSessionAfterTheTiming_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log, sessionCount: 5), [SavedSnack], Writes(log, sessionCount: 5));
        cut.Find("button[aria-label='More sessions']").Click();
        cut.Find("#Break0After").Change("4");

        cut.Find("form").Submit();

        Assert.Equal(["PATCH /api/roundRobins/" + Saved.Id, "PATCH " + BreakPath(SavedSnack)], log);
    }

    [Fact]
    public void RefuseTwoBreaksSwappingPlaces_AndSendNothing_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedFirst, SavedSnack], Writes(log));
        cut.Find("#Break0After").Change("2");
        cut.Find("#Break1After").Change("1");

        cut.Find("form").Submit();

        Assert.Empty(log);
        Assert.Contains("Two breaks can't swap places in one save.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplainTheDuplicateGap_WhenASavedBreakIsMovedOntoAnother_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Writes(log), [SavedFirst, SavedSnack], Writes(log));
        cut.Find("#Break0After").Change("2");

        cut.Find("form").Submit();

        Assert.Empty(log);
        Assert.Contains("There's already a break after Session 2.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void DropTheRowAndSaySo_WhenAChangedBreakWasRemovedByAnotherDirector_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(
            Writes(log), [SavedSnack], Writes(log, breakPatch: HttpStatusCode.NotFound));
        cut.Find("#Break0Minutes").Change("45");

        cut.Find("form").Submit();

        Assert.False(_open!.IsCompleted);
        Assert.Empty(cut.FindAll(".rrt-break"));
        Assert.Contains("a break was removed by someone else", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SayTheBreakWasRemovedButTheTimingWasRefused_AndCloseWithTheSavedRoundRobinOnCancel_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(
            Writes(log, roundRobinPatch: HttpStatusCode.UnprocessableEntity), [SavedSnack], Writes(log));
        cut.Find("button[aria-label='Remove this break']").Click();

        cut.Find("form").Submit();

        Assert.False(_open!.IsCompleted);
        Assert.Contains("Your break changes were saved, but the timing wasn't.", cut.Markup, StringComparison.Ordinal);
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Cancel").Click();
        Assert.IsType<RoundRobinDto>((object)_open.Result);
    }

    [Fact]
    public void ShowTheSavedBreakInThePreview_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(breaks: [SavedSnack]);

        Assert.Contains(cut.FindAll(".rrt-slots li"), li => li.TextContent.Trim() == "Snack break · 10:25–10:55");
        Assert.Contains("Runs 9:00 AM – 12:20 PM (was 11:55 AM without the break).", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SayASavedBreakGoesToo_WhenTheCountIsLoweredBelowIt_ForEdit()
    {
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(breaks: [SavedSnack]);

        cut.Find("#RoundRobinSessionCount").Change("2");

        Assert.Contains("The snack break after Session 2 goes with it.", cut.Find(".rrt-reduction").TextContent, StringComparison.Ordinal);
        Assert.Contains("This break goes with the removed session.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SaveOnlyTheNewBreaks_AndCloseWithTheSavedRoundRobin_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(Api(log, Saved.Id), [SavedSnack], Api(log, Saved.Id));
        AddBreakRow(cut);

        cut.Find("form").Submit();

        Assert.Equal(["PATCH /api/roundRobins/" + Saved.Id, "POST /api/roundRobinBreaks"], log);
        Assert.IsType<RoundRobinDto>((object)_open!.Result);
    }

    [Fact]
    public void StayOpenAndSayTheTimingWasSaved_WhenABreakIsRefused_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(
            Api(log, Saved.Id), [], Api(log, Saved.Id, HttpStatusCode.UnprocessableEntity));
        AddBreakRow(cut);

        cut.Find("form").Submit();

        Assert.False(_open!.IsCompleted);
        Assert.Contains("The timing was saved, but a break was refused.", cut.Find("[role=alert].rz-alert, .rz-alert").TextContent, StringComparison.Ordinal);
        Assert.Contains("A Break lasts 5 to 120 minutes.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void CloseWithTheSavedRoundRobinOnCancel_WhenTheTimingWasAlreadySaved_ForEdit()
    {
        var log = new List<string>();
        IRenderedComponent<RoundRobinTimingDialog> cut = RenderEdit(
            Api(log, Saved.Id), [], Api(log, Saved.Id, HttpStatusCode.UnprocessableEntity));
        AddBreakRow(cut);
        cut.Find("form").Submit();

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Cancel").Click();

        Assert.IsType<RoundRobinDto>((object)_open!.Result);
    }
}
