using System.Net;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>
/// bUnit coverage of <see cref="CreateRoundRobinDialog"/> (P7-6, #150) against wireframe 7c. Loose JS interop
/// reports no timezone, so every test reads the dialog in UTC (see <c>BrowserTimeZoneAccessor</c>'s remarks).
/// </remarks>
public class CreateRoundRobinDialogShould : BunitContext
{
    private static readonly Guid TabId = Guid.NewGuid();
    private static readonly Guid SubTabId = Guid.NewGuid();
    private static readonly DateTimeOffset EventStart = new(2026, 6, 12, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EventEnd = new(2026, 6, 14, 14, 0, 0, TimeSpan.Zero);

    private static readonly ScreenRow Screen = new(
        ScreenKind.SubTab, "Round Robin", "Day Activities", TabId, SubTabId, ScreenHolds.Activities, 2, 3, null);

    private Task<dynamic?>? _open;

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public CreateRoundRobinDialogShould()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<BrowserTimeZoneAccessor>();
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
    }

    private IRenderedComponent<CreateRoundRobinDialog> RenderDialog(
        HttpMessageHandler? handler = null, DateTimeOffset? eventStart = null, DateTimeOffset? eventEnd = null)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinClient(handler ?? StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError)));
        var dialogService = Services.GetRequiredService<DialogService>();
        _open = dialogService.OpenAsync("New Round Robin", _ => builder => { });

        return Render<CreateRoundRobinDialog>(parameters => parameters
            .Add(c => c.Screen, Screen)
            .Add(c => c.EventStartsAt, eventStart)
            .Add(c => c.EventEndsAt, eventEnd));
    }

    private static string Value(IRenderedComponent<CreateRoundRobinDialog> cut, string id) => cut.Find($"#{id}").GetAttribute("value") ?? "";

    private static HttpMessageHandler Created(Guid id) => StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.Created, new
    {
        data = new
        {
            type = "roundRobins",
            id = id.ToString(),
            attributes = new { tabId = TabId, subTabId = SubTabId, startsAt = EventStart, sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 }
        }
    });

    private static void Fill(IRenderedComponent<CreateRoundRobinDialog> cut, string start = "2026-06-13T09:00") =>
        cut.Find("#RoundRobinStartsAt").Change(start);

    [Fact]
    public void PrefillTheWireframesDefaults_AndStartDayTwoAtNine_WhenTheEventSpansThreeDays()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        Assert.Equal("2026-06-13T09:00:00", Value(cut, "RoundRobinStartsAt"));
        Assert.Equal("4", Value(cut, "RoundRobinSessionCount"));
        Assert.Equal("40", Value(cut, "RoundRobinSessionMinutes"));
        Assert.Equal("5", Value(cut, "RoundRobinChangeoverMinutes"));
    }

    [Fact]
    public void LeaveTheStartBlankAndAskForIt_WhenTheEventHasNoDates()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog();

        Assert.Equal("", Value(cut, "RoundRobinStartsAt"));
        Assert.Contains("Pick a start time to see the session times.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void PreviewEverySession_AndTheRunsLine()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        string[] slots = [.. cut.FindAll(".crr-slots li").Select(li => li.TextContent.Trim())];

        Assert.Equal(["1 · 9:00–9:40", "2 · 9:45–10:25", "3 · 10:30–11:10", "4 · 11:15–11:55"], slots);
        Assert.Contains("Runs 9:00 – 11:55 AM.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void RecomputeThePreview_WhenTheSessionLengthChanges()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("#RoundRobinSessionMinutes").Change("30");

        Assert.Equal("1 · 9:00–9:30", cut.Find(".crr-slots li").TextContent.Trim());
    }

    [Fact]
    public void AddASession_WhenPlusIsClicked_AndDisablePlusAtSix()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("button[aria-label='More sessions']").Click();
        cut.Find("button[aria-label='More sessions']").Click();

        Assert.Equal("6", Value(cut, "RoundRobinSessionCount"));
        Assert.True(cut.Find("button[aria-label='More sessions']").HasAttribute("disabled"));
        Assert.Contains("6 is the most a Round Robin can hold.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void DisableMinusAtOne()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("#RoundRobinSessionCount").Change("1");

        Assert.True(cut.Find("button[aria-label='Fewer sessions']").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("7", "6")]
    [InlineData("40", "6")]
    [InlineData("0", "1")]
    public void SnapATypedSessionCountIntoRange(string typed, string expected)
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

        cut.Find("#RoundRobinSessionCount").Change(typed);

        Assert.Equal(expected, Value(cut, "RoundRobinSessionCount"));
    }

    [Fact]
    public void LeaveTheCountAlone_WhenTheTextIsNotANumber()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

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
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(handler, EventStart, EventEnd);

        Fill(cut, "2026-06-14T12:00");
        cut.Find("form").Submit();

        Assert.Contains("after the Event ends", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.False(called);
        Assert.False(_open!.IsCompleted);
    }

    [Fact]
    public void ClearTheShownProblem_WhenTheStartIsCorrected()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);
        Fill(cut, "2026-06-14T12:00");
        cut.Find("form").Submit();
        Assert.NotEmpty(cut.FindAll("[role=alert]"));

        Fill(cut);

        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void ClearTheShownProblem_WhenTheSessionCountIsStepped()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);
        Fill(cut, "2026-06-14T12:00");
        cut.Find("form").Submit();

        cut.Find("button[aria-label='Fewer sessions']").Click();

        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void AskForAStart_WhenNoneIsSet_ForCreate()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog();

        cut.Find("form").Submit();

        Assert.Contains(cut.FindAll("[role=alert]"), e => e.TextContent.Contains("start", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CloseWithTheNewId_WhenApiCreatesTheRoundRobin()
    {
        var id = Guid.NewGuid();
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(Created(id), EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.True(_open!.IsCompleted);
        Assert.Equal(id, (Guid)_open.Result);
    }

    [Fact]
    public void CloseWithNothing_WhenCancelIsClicked()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(eventStart: EventStart, eventEnd: EventEnd);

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
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(handler, EventStart, EventEnd);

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
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(handler, EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.Contains(expected, cut.Markup, StringComparison.Ordinal);
        Assert.False(_open!.IsCompleted);
    }

    [Fact]
    public void ShowAnAlert_WhenApiIsUnavailable()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")), EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.Contains("Something went wrong creating the Round Robin", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowAnAlert_WhenApiRefusesTheCaller()
    {
        IRenderedComponent<CreateRoundRobinDialog> cut = RenderDialog(
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden), EventStart, EventEnd);

        cut.Find("form").Submit();

        Assert.Contains("don't have permission", cut.Markup, StringComparison.Ordinal);
    }
}
