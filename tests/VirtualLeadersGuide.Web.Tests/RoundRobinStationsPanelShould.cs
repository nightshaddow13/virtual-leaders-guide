using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Radzen.Blazor;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>bUnit coverage of <see cref="RoundRobinStationsPanel"/> (P7-9, #153; wireframes 7d and 7f).</remarks>
public class RoundRobinStationsPanelShould : BunitContext
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    private static readonly Guid TabId = Guid.NewGuid();
    private static readonly Guid SubTabId = Guid.NewGuid();

    private readonly RoundRobinDto _roundRobin = new()
    {
        Id = Guid.NewGuid(), TabId = TabId, SubTabId = SubTabId,
        StartsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero), SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
    };

    private readonly SectionDto _canoeing = new() { Id = Guid.NewGuid(), ParentSubTabId = SubTabId, Name = "Canoeing", SortOrder = 0 };
    private readonly SectionDto _fieldGames = new() { Id = Guid.NewGuid(), ParentSubTabId = SubTabId, Name = "Field Games", SortOrder = 1 };

    private int _changedRaised;
    private int _staleRaised;
    private int _deniedRaised;

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public RoundRobinStationsPanelShould() => JSInterop.Mode = JSRuntimeMode.Loose;

    private RoundRobinStationDto StationFor(SectionDto section, int sortOrder) =>
        new() { Id = Guid.NewGuid(), RoundRobinId = _roundRobin.Id, SectionId = section.Id, SortOrder = sortOrder };

    private PlacementTreeDto TreeWith(IReadOnlyList<SectionDto> sections, IReadOnlyList<RoundRobinStationDto> stations) => new()
    {
        Sections = sections,
        RoundRobinStations = stations,
        Placements =
        [
            new PlacementDto { Id = Guid.NewGuid(), ActivityId = Guid.NewGuid(), TabId = TabId, SubTabId = SubTabId, SectionId = _canoeing.Id, SortOrder = 0 },
            new PlacementDto { Id = Guid.NewGuid(), ActivityId = Guid.NewGuid(), TabId = TabId, SubTabId = SubTabId, SectionId = _canoeing.Id, SortOrder = 1 }
        ]
    };

    private IRenderedComponent<RoundRobinStationsPanel> RenderPanel(PlacementTreeDto tree, HttpMessageHandler handler)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinStationClient(handler));

        return Render<RoundRobinStationsPanel>(parameters => parameters
            .Add(p => p.Tree, tree)
            .Add(p => p.RoundRobin, _roundRobin)
            .Add(p => p.ScreenLabel, "Day Activities › Round Robin")
            .Add(p => p.OnChanged, EventCallback.Factory.Create(this, () => _changedRaised++))
            .Add(p => p.OnStale, EventCallback.Factory.Create(this, () => _staleRaised++))
            .Add(p => p.OnDenied, EventCallback.Factory.Create(this, () => _deniedRaised++)));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body)
    {
        var response = new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        return response;
    }

    private HttpResponseMessage Created(Guid sectionId, int sortOrder) => Json(HttpStatusCode.Created, new
    {
        data = new
        {
            type = "roundRobinStations", id = Guid.NewGuid().ToString(),
            attributes = new { eventId = Guid.NewGuid(), roundRobinId = _roundRobin.Id, sectionId, sortOrder }
        }
    });

    private static async Task SelectAsync(IRenderedComponent<RoundRobinStationsPanel> cut, Guid sectionId)
    {
        IRenderedComponent<RadzenDropDown<Guid?>> dropDown = cut.FindComponent<RadzenDropDown<Guid?>>();
        await cut.InvokeAsync(() => dropDown.Instance.ValueChanged.InvokeAsync(sectionId));
    }

    private static void ClickAdd(IRenderedComponent<RoundRobinStationsPanel> cut) =>
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Add").Click();

    [Fact]
    public void ListTheStationsInOrderWithTheirActivityCountsAndTheSummary()
    {
        RoundRobinStationDto station = StationFor(_canoeing, 0);

        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(
            TreeWith([_canoeing, _fieldGames], [station]), StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.Contains("1 of 2 Sections", cut.Markup);
        Assert.Contains("Canoeing", cut.Find(".rrp-list").TextContent);
        Assert.Contains("· 2 Activities", cut.Find(".rrp-list").TextContent);
        Assert.Contains("Only Sections on this Sub Tab can be Stations.", cut.Markup);
    }

    [Fact]
    public void ColourEachStripeFromItsStationsSortOrder()
    {
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(
            TreeWith([_canoeing, _fieldGames], [StationFor(_canoeing, 0), StationFor(_fieldGames, 3)]),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        IReadOnlyList<string?> stripes = [.. cut.FindAll(".rrp-stripe").Select(s => s.GetAttribute("style"))];

        Assert.Contains("var(--vlg-dusk)", stripes[0]);
        Assert.Contains("var(--vlg-amber)", stripes[1]);
    }

    [Fact]
    public async Task AppendTheNewStationInPlace_WhenASectionIsAdded()
    {
        var requests = new List<(string Method, string Path)>();
        var handler = new StubHttpMessageHandler(request =>
        {
            requests.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
            return Created(_fieldGames.Id, sortOrder: 1);
        });
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(TreeWith([_canoeing, _fieldGames], [StationFor(_canoeing, 0)]), handler);

        await SelectAsync(cut, _fieldGames.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Contains("2 of 2 Sections", cut.Markup));
        Assert.Equal([("POST", "/api/roundRobinStations")], requests);
        Assert.Equal(2, cut.FindAll(".rrp-list li").Count);
        Assert.Equal(1, _changedRaised);
        Assert.Equal(0, _staleRaised);
    }

    [Fact]
    public void KeepAddDisabled_UntilASectionIsChosen()
    {
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(
            TreeWith([_canoeing], []), StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.True(cut.FindAll("button").First(b => b.TextContent.Trim() == "Add").HasAttribute("disabled"));
    }

    [Fact]
    public void RemoveTheRowAtOnceWithNoConfirm_WhenTheCrossIsClicked()
    {
        var requests = new List<(string Method, string Path)>();
        RoundRobinStationDto station = StationFor(_canoeing, 0);
        var handler = new StubHttpMessageHandler(request =>
        {
            requests.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(TreeWith([_canoeing, _fieldGames], [station]), handler);

        cut.Find("button[aria-label='Remove Canoeing']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".rrp-list li")));
        Assert.Equal([("DELETE", $"/api/roundRobinStations/{station.Id}")], requests);
        Assert.Contains("0 of 2 Sections", cut.Markup);
    }

    [Fact]
    public void DisableTheDropDownAndSayWhy_WhenEverySectionIsAlreadyAStation()
    {
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(
            TreeWith([_canoeing], [StationFor(_canoeing, 0)]), StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.True(cut.FindComponent<RadzenDropDown<Guid?>>().Instance.Disabled);
        Assert.Contains("Every Section here is already a Station", cut.Markup);
    }

    [Fact]
    public void ShowTheNoSectionsMessageInPlaceOfThePicker_WhenTheScreenHasNone()
    {
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(
            TreeWith([], []), StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.Contains("Day Activities › Round Robin has no Sections yet, so there's nothing to rotate through.", cut.Markup.Replace("&#x203A;", "›"));
        Assert.Empty(cut.FindComponents<RadzenDropDown<Guid?>>());
    }

    [Fact]
    public async Task RaiseStaleAndSayWhy_WhenTheSectionCanNoLongerBeAdded()
    {
        var handler = new StubHttpMessageHandler(_ => Json(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Not a Section on this screen.", source = new { pointer = "/data/attributes/sectionId" } } }
        }));
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(TreeWith([_canoeing], []), handler);

        await SelectAsync(cut, _canoeing.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _staleRaised));
        Assert.Equal(0, _changedRaised);
        Assert.Contains("can no longer be added", cut.Markup);
    }

    [Fact]
    public async Task RaiseStaleAndSayTheSectionIsAlreadyAStation_WhenTheSectionIsAlreadyAStationElsewhere()
    {
        var handler = new StubHttpMessageHandler(_ => Json(HttpStatusCode.Conflict, new
        {
            errors = new[] { new { status = "409", code = "station-duplicate", title = "Resource conflict." } }
        }));
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(TreeWith([_canoeing], []), handler);

        await SelectAsync(cut, _canoeing.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _staleRaised));
        Assert.Equal(0, _changedRaised);
        Assert.Contains("That Section is already a Station.", cut.Markup);
        Assert.DoesNotContain("can no longer be added", cut.Markup);
    }

    [Fact]
    public async Task RaiseDenied_WhenApiRefusesTheCaller()
    {
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(
            TreeWith([_canoeing], []), StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden));

        await SelectAsync(cut, _canoeing.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _deniedRaised));
        Assert.Equal(0, _changedRaised);
        Assert.Equal(0, _staleRaised);
    }

    [Fact]
    public async Task ShowAnErrorAndKeepTheList_WhenTheStoreIsUnreachable()
    {
        IRenderedComponent<RoundRobinStationsPanel> cut = RenderPanel(
            TreeWith([_canoeing], []), StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError));

        await SelectAsync(cut, _canoeing.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Contains("Something went wrong saving that.", cut.Markup));
        Assert.Empty(cut.FindAll(".rrp-list li"));
    }
}
