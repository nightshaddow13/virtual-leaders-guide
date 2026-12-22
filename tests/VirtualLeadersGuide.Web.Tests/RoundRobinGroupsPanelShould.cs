using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Radzen.Blazor;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.Groups;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>bUnit coverage of <see cref="RoundRobinGroupsPanel"/> (P7-10, #154; wireframe 7d's Groups panel).</remarks>
public class RoundRobinGroupsPanelShould : BunitContext
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    private static readonly Guid EventId = Guid.NewGuid();

    private readonly RoundRobinDto _roundRobin = new()
    {
        Id = Guid.NewGuid(), TabId = Guid.NewGuid(), SubTabId = null,
        StartsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero), SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
    };

    private readonly GroupDto _den1 = new() { Id = Guid.NewGuid(), EventId = EventId, Name = "Den 1", SortOrder = 0 };
    private readonly GroupDto _den2 = new() { Id = Guid.NewGuid(), EventId = EventId, Name = "Den 2", SortOrder = 1 };

    private int _changedRaised;
    private int _staleRaised;
    private int _deniedRaised;

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public RoundRobinGroupsPanelShould() => JSInterop.Mode = JSRuntimeMode.Loose;

    private RoundRobinGroupDto Taking(GroupDto group, int sortOrder) =>
        new() { Id = Guid.NewGuid(), RoundRobinId = _roundRobin.Id, GroupId = group.Id, SortOrder = sortOrder };

    private IRenderedComponent<RoundRobinGroupsPanel> RenderPanel(
        IReadOnlyList<GroupDto> groups, IReadOnlyList<RoundRobinGroupDto> participation, HttpMessageHandler handler)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinGroupClient(handler));

        return Render<RoundRobinGroupsPanel>(parameters => parameters
            .Add(p => p.Groups, groups)
            .Add(p => p.Participation, participation)
            .Add(p => p.RoundRobin, _roundRobin)
            .Add(p => p.EventId, EventId)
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

    private HttpResponseMessage Created(Guid groupId, int sortOrder) => Json(HttpStatusCode.Created, new
    {
        data = new
        {
            type = "roundRobinGroups", id = Guid.NewGuid().ToString(),
            attributes = new { eventId = EventId, roundRobinId = _roundRobin.Id, groupId, sortOrder }
        }
    });

    private static async Task SelectAsync(IRenderedComponent<RoundRobinGroupsPanel> cut, Guid groupId)
    {
        IRenderedComponent<RadzenDropDown<Guid?>> dropDown = cut.FindComponent<RadzenDropDown<Guid?>>();
        await cut.InvokeAsync(() => dropDown.Instance.ValueChanged.InvokeAsync(groupId));
    }

    private static void ClickAdd(IRenderedComponent<RoundRobinGroupsPanel> cut) =>
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Add").Click();

    [Fact]
    public void ListTheParticipatingGroupsInOrderWithTheSummaryAndTheCaption()
    {
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel(
            [_den1, _den2], [Taking(_den2, 0)], StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.Equal("Groups", cut.Find("h2").TextContent);
        Assert.Contains("1 of 2 Groups", cut.Markup);
        Assert.Equal(["Den 2"], cut.FindAll(".rrp-name").Select(n => n.TextContent.Trim()));
        Assert.Contains("Order as added, new ones go last.", cut.Markup);
        Assert.Equal($"dashboard/events/{EventId}/groups", cut.Find("a").GetAttribute("href"));
    }

    [Fact]
    public async Task AppendTheNewRowInPlace_WhenAGroupIsAdded()
    {
        var requests = new List<(string Method, string Path)>();
        var handler = new StubHttpMessageHandler(request =>
        {
            requests.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
            return Created(_den2.Id, sortOrder: 1);
        });
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel([_den1, _den2], [Taking(_den1, 0)], handler);

        await SelectAsync(cut, _den2.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Contains("2 of 2 Groups", cut.Markup));
        Assert.Equal([("POST", "/api/roundRobinGroups")], requests);
        Assert.Equal(["Den 1", "Den 2"], cut.FindAll(".rrp-name").Select(n => n.TextContent.Trim()));
        Assert.Equal(1, _changedRaised);
        Assert.Equal(0, _staleRaised);
    }

    [Fact]
    public void RemoveTheRowAtOnceWithNoConfirm_WhenTheCrossIsClicked()
    {
        var requests = new List<(string Method, string Path)>();
        RoundRobinGroupDto row = Taking(_den1, 0);
        var handler = new StubHttpMessageHandler(request =>
        {
            requests.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel([_den1, _den2], [row], handler);

        cut.Find("button[aria-label='Remove Den 1']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".rrp-list li")));
        Assert.Equal([("DELETE", $"/api/roundRobinGroups/{row.Id}")], requests);
        Assert.Contains("0 of 2 Groups", cut.Markup);
        Assert.Equal(1, _changedRaised);
    }

    [Fact]
    public void DisableThePickerAndSayWhy_WhenEveryGroupAlreadyTakesPart()
    {
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel(
            [_den1], [Taking(_den1, 0)], StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.True(cut.FindComponent<RadzenDropDown<Guid?>>().Instance.Disabled);
        Assert.Contains("Every Group is already taking part", cut.Markup);
    }

    [Fact]
    public void ShowTheNoGroupsMessageWithALinkToTheGroupsScreen_WhenTheEventHasNone()
    {
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel([], [], StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.Contains("This Event has no Groups yet.", cut.Markup);
        Assert.Empty(cut.FindComponents<RadzenDropDown<Guid?>>());
        Assert.Equal($"dashboard/events/{EventId}/groups", cut.Find(".rrp-empty a").GetAttribute("href"));
    }

    [Fact]
    public async Task RaiseStaleAndSayWhy_WhenTheGroupCanNoLongerBeAdded()
    {
        var handler = new StubHttpMessageHandler(_ => Json(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Not a Group on this Event.", source = new { pointer = "/data/attributes/groupId" } } }
        }));
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel([_den1], [], handler);

        await SelectAsync(cut, _den1.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _staleRaised));
        Assert.Contains("That Group can no longer be added.", cut.Markup);
        Assert.Equal(0, _changedRaised);
    }

    [Fact]
    public async Task RaiseStaleAndSayTheGroupIsAlreadyTakingPart_WhenAnotherAddGotThereFirst()
    {
        var handler = new StubHttpMessageHandler(_ => Json(HttpStatusCode.Conflict, new
        {
            errors = new[] { new { status = "409", code = "round-robin-group-duplicate", title = "Resource conflict." } }
        }));
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel([_den1], [], handler);

        await SelectAsync(cut, _den1.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _staleRaised));
        Assert.Contains("That Group is already taking part.", cut.Markup);
    }

    [Fact]
    public async Task RaiseDenied_WhenApiRefusesTheCaller()
    {
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel(
            [_den1], [], StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden));

        await SelectAsync(cut, _den1.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _deniedRaised));
        Assert.Equal(0, _staleRaised);
    }

    [Fact]
    public void ResetItsListFromTheNewParticipation_WhenThePageReloads()
    {
        IRenderedComponent<RoundRobinGroupsPanel> cut = RenderPanel(
            [_den1, _den2], [Taking(_den1, 0)], StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        cut.Render(parameters => parameters.Add(p => p.Participation, [Taking(_den2, 0)]));

        Assert.Equal(["Den 2"], cut.FindAll(".rrp-name").Select(n => n.TextContent.Trim()));
    }
}
