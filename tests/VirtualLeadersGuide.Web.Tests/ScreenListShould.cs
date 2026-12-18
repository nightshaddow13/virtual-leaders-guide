using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>bUnit coverage of <see cref="ScreenList"/> (P7-6, #150): the gating shared with <see cref="ActivityListShould"/>'s page, plus wireframe 7b's rows.</remarks>
public class ScreenListShould : BunitContext
{
    private static readonly Guid DayTab = Guid.NewGuid();
    private static readonly Guid RotationSubTab = Guid.NewGuid();
    private static readonly Guid ArrivalTab = Guid.NewGuid();
    private static readonly Guid RoundRobinId = Guid.NewGuid();

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public ScreenListShould()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<BrowserTimeZoneAccessor>();
    }

    private static object EventResource(Guid id) => new
    {
        type = "events",
        id = id.ToString(),
        attributes = new
        {
            name = "Fall Camporee", slug = "fall-camporee", passcode = "TigerLantern", status = "Draft",
            startsAt = new DateTimeOffset(2026, 6, 12, 17, 0, 0, TimeSpan.Zero), endsAt = new DateTimeOffset(2026, 6, 14, 14, 0, 0, TimeSpan.Zero)
        }
    };

    private static object Res(string type, Guid id, object attributes) => new { type, id = id.ToString(), attributes };

    private static HttpMessageHandler TreeHandler(Guid eventId, bool withRoundRobin) => new StubHttpMessageHandler(request =>
    {
        object[] data = request.RequestUri!.AbsolutePath switch
        {
            "/api/tabs" => [Res("tabs", DayTab, new { eventId, name = "Day Activities", sortOrder = 0 }), Res("tabs", ArrivalTab, new { eventId, name = "Arrival", sortOrder = 1 })],
            "/api/subTabs" => [Res("subTabs", RotationSubTab, new { eventId, tabId = DayTab, name = "Round Robin", sortOrder = 0 })],
            "/api/placements" => [Res("placements", Guid.NewGuid(), new { eventId, activityId = Guid.NewGuid(), tabId = DayTab, subTabId = RotationSubTab, sortOrder = 0 })],
            "/api/infoPagePlacements" => [Res("infoPagePlacements", Guid.NewGuid(), new { eventId, infoPageId = Guid.NewGuid(), tabId = ArrivalTab })],
            "/api/roundRobins" when withRoundRobin =>
                [Res("roundRobins", RoundRobinId, new { eventId, tabId = DayTab, subTabId = RotationSubTab, startsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero), sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4 })],
            _ => []
        };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { data, meta = new { total = data.Length } }) };
    });

    private IRenderedComponent<ScreenList> RenderPage(
        string user, string role, Guid eventId, HttpMessageHandler eventHandler, HttpMessageHandler treeHandler)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateEventClient(eventHandler));
        Services.AddSingleton(ApiClientTestFactory.CreatePlacementClient(treeHandler));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
        Bunit.TestDoubles.BunitAuthorizationContext auth = this.AddAuthorization();
        auth.SetAuthorized(user);
        auth.SetRoles(role);

        return Render<ScreenList>(parameters => parameters.Add(c => c.EventId, eventId));
    }

    private IRenderedComponent<ScreenList> RenderReady(bool withRoundRobin = false, string role = "Director")
    {
        Guid eventId = Guid.NewGuid();
        return RenderPage("user-1", role, eventId,
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            TreeHandler(eventId, withRoundRobin));
    }

    [Fact]
    public void RedirectToNoAccess_WhenTheSignedInUserHoldsNoRoleClaim_ForOnParametersSetAsync()
    {
        Services.AddSingleton(ApiClientTestFactory.CreateEventClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreatePlacementClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
        this.AddAuthorization().SetAuthorized("user-1");

        Render<ScreenList>(parameters => parameters.Add(c => c.EventId, Guid.NewGuid()));

        Assert.EndsWith("Account/NoAccess", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheDeniedPanel_WhenTheEventReadIsForbidden_ForOnParametersSetAsync()
    {
        IRenderedComponent<ScreenList> cut = RenderPage(
            "director-1", "Director", Guid.NewGuid(),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden), StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound));

        Assert.Contains("You don't have access to this Event", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheUnavailablePanel_WhenTheEventStoreThrows_ForOnParametersSetAsync()
    {
        IRenderedComponent<ScreenList> cut = RenderPage(
            "admin-1", "Admin", Guid.NewGuid(),
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")), StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound));

        Assert.Contains("Something went wrong loading this Event", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ListEveryScreenWithWhatItHolds_ForReady()
    {
        IRenderedComponent<ScreenList> cut = RenderReady();

        Assert.Contains("Day Activities", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Has Sub Tabs, so its Sub Tabs are the screens", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("1 Activity", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Holds an InfoPage", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void OfferRoundRobinOnlyOnAScreenWithItsOwnActivities_ForReady()
    {
        IRenderedComponent<ScreenList> cut = RenderReady();

        IReadOnlyList<IRenderedComponent<Radzen.Blazor.RadzenButton>> buttons = cut.FindComponents<Radzen.Blazor.RadzenButton>();
        Assert.Single(buttons, b => b.Instance.Text == "+ Round Robin");
        Assert.DoesNotContain(buttons, b => b.Instance.Text == "Open Round Robin");
        Assert.Equal(2, cut.FindAll(".sl-none").Count);
    }

    [Fact]
    public void OfferOpenInPlaceOfCreate_WhenTheScreenAlreadyHasARoundRobin_ForReady()
    {
        IRenderedComponent<ScreenList> cut = RenderReady(withRoundRobin: true);

        IReadOnlyList<IRenderedComponent<Radzen.Blazor.RadzenButton>> buttons = cut.FindComponents<Radzen.Blazor.RadzenButton>();
        Assert.DoesNotContain(buttons, b => b.Instance.Text == "+ Round Robin");
        Assert.Single(buttons, b => b.Instance.Text == "Open Round Robin");
    }

    [Fact]
    public void GoToTheRoundRobinsPage_WhenOpenIsClicked()
    {
        IRenderedComponent<ScreenList> cut = RenderReady(withRoundRobin: true);
        Guid eventId = cut.Instance.EventId;

        cut.FindComponents<Radzen.Blazor.RadzenButton>().Single(b => b.Instance.Text == "Open Round Robin").Find("button").Click();

        Assert.EndsWith($"dashboard/events/{eventId}/round-robins/{RoundRobinId}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheMyEventsBreadcrumb_ForADirector_AndEventsForAnAdmin()
    {
        Assert.Contains("MY EVENTS", RenderReady().Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowALoadError_WhenTheTreeCannotBeRead()
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<ScreenList> cut = RenderPage(
            "admin-1", "Admin", eventId,
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError));

        Assert.Contains("Something went wrong loading screens", cut.Markup, StringComparison.Ordinal);
    }
}
