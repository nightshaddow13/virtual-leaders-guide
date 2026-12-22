using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>bUnit coverage of <see cref="RoundRobinDetail"/> (P7-6, #150): wireframe 7d's header and the computed Session times, in UTC (loose JS interop reports no timezone).</remarks>
public class RoundRobinDetailShould : BunitContext
{
    private static readonly Guid TabId = Guid.NewGuid();
    private static readonly Guid SubTabId = Guid.NewGuid();
    private static readonly Guid RoundRobinId = Guid.NewGuid();
    private static readonly Guid CanoeingId = Guid.NewGuid();
    private static readonly Guid FieldGamesId = Guid.NewGuid();

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public RoundRobinDetailShould()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<BrowserTimeZoneAccessor>();
    }

    private static object EventResource(Guid id) => new
    {
        type = "events", id = id.ToString(),
        attributes = new { name = "Fall Camporee", slug = "fall-camporee", passcode = "TigerLantern", status = "Draft", startsAt = (DateTimeOffset?)null, endsAt = (DateTimeOffset?)null }
    };

    private static object RoundRobinResource(string? name, Guid? subTab) => new
    {
        type = "roundRobins", id = RoundRobinId.ToString(),
        attributes = new
        {
            eventId = Guid.NewGuid(), tabId = TabId, subTabId = subTab, name,
            startsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero), sessionMinutes = 40, changeoverMinutes = 5, sessionCount = 4
        }
    };

    private static HttpMessageHandler TreeHandler(Guid eventId, bool withTab = true) => new StubHttpMessageHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new
        {
            data = request.RequestUri!.AbsolutePath switch
            {
                "/api/tabs" when withTab => new object[] { new { type = "tabs", id = TabId.ToString(), attributes = new { eventId, name = "Day Activities", sortOrder = 0 } } },
                "/api/subTabs" => [new { type = "subTabs", id = SubTabId.ToString(), attributes = new { eventId, tabId = TabId, name = "Round Robin", sortOrder = 0 } }],
                "/api/sections" => [
                    new { type = "sections", id = CanoeingId.ToString(), attributes = new { eventId, parentSubTabId = (Guid?)SubTabId, parentTabId = (Guid?)null, name = "Canoeing", sortOrder = 0 } },
                    new { type = "sections", id = FieldGamesId.ToString(), attributes = new { eventId, parentSubTabId = (Guid?)SubTabId, parentTabId = (Guid?)null, name = "Field Games", sortOrder = 1 } }],
                "/api/roundRobinStations" => [new { type = "roundRobinStations", id = Guid.NewGuid().ToString(), attributes = new { eventId, roundRobinId = RoundRobinId, sectionId = CanoeingId, sortOrder = 0 } }],
                _ => []
            }
        })
    });

    private static readonly Guid Den1Id = Guid.NewGuid();
    private static readonly Guid Den2Id = Guid.NewGuid();

    /// <summary>Answers <c>/api/groups</c> with two Groups and <c>/api/roundRobinGroups</c> with Den 1 taking part.</summary>
    private static HttpMessageHandler GroupsHandler(Guid eventId, HttpStatusCode participationStatus = HttpStatusCode.OK) => new StubHttpMessageHandler(request =>
    {
        bool participation = request.RequestUri!.AbsolutePath == "/api/roundRobinGroups";
        if (participation && participationStatus != HttpStatusCode.OK)
        {
            return new HttpResponseMessage(participationStatus);
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                data = participation
                    ? new object[] { new { type = "roundRobinGroups", id = Guid.NewGuid().ToString(), attributes = new { eventId, roundRobinId = RoundRobinId, groupId = Den1Id, sortOrder = 0 } } }
                    : [
                        new { type = "groups", id = Den1Id.ToString(), attributes = new { eventId, name = "Den 1", sortOrder = 0 } },
                        new { type = "groups", id = Den2Id.ToString(), attributes = new { eventId, name = "Den 2", sortOrder = 1 } }]
            })
        };
    });

    /// <summary>The grid Api would compute for one Station (Canoeing) and one Group (Den 1) over the four Sessions of <see cref="RoundRobinResource"/>.</summary>
    private static HttpMessageHandler GridHandler(HttpStatusCode status = HttpStatusCode.OK)
    {
        DateTimeOffset start = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);
        return status != HttpStatusCode.OK
            ? StubHttpMessageHandler.RespondingWith(status)
            : StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new
            {
                sessions = Enumerable.Range(0, 4).Select(i => new { number = i + 1, startsAt = start.AddMinutes(i * 45), endsAt = start.AddMinutes(i * 45 + 40) }),
                stations = new[] { new { sectionId = CanoeingId, name = "Canoeing", sortOrder = 0 } },
                rows = new[] { new { groupId = Den1Id, name = "Den 1", cells = new Guid?[] { CanoeingId, CanoeingId, CanoeingId, CanoeingId } } }
            });
    }

    private IRenderedComponent<RoundRobinDetail> RenderPage(
        string role, HttpMessageHandler eventHandler, HttpMessageHandler roundRobinHandler, HttpMessageHandler treeHandler,
        HttpMessageHandler? groupsHandler = null, HttpMessageHandler? breaksHandler = null, int? breaksNotSaved = null,
        HttpMessageHandler? gridHandler = null)
    {
        groupsHandler ??= StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = Array.Empty<object>() });
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinGridClient(gridHandler ?? GridHandler()));
        Services.AddSingleton(ApiClientTestFactory.CreateGroupClient(groupsHandler));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinGroupClient(groupsHandler));
        Services.AddSingleton(ApiClientTestFactory.CreateEventClient(eventHandler));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinClient(roundRobinHandler));
        Services.AddSingleton(ApiClientTestFactory.CreatePlacementClient(treeHandler));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinStationClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinBreakClient(breaksHandler ?? StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = Array.Empty<object>() })));
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
        Bunit.TestDoubles.BunitAuthorizationContext auth = this.AddAuthorization();
        auth.SetAuthorized("user-1");
        auth.SetRoles(role);

        if (breaksNotSaved is not null)
        {
            var navigation = Services.GetRequiredService<NavigationManager>();
            navigation.NavigateTo(navigation.GetUriWithQueryParameter("breaksNotSaved", breaksNotSaved.Value));
        }

        return Render<RoundRobinDetail>(parameters => parameters
            .Add(c => c.EventId, Guid.NewGuid())
            .Add(c => c.RoundRobinId, RoundRobinId));
    }

    private IRenderedComponent<RoundRobinDetail> RenderReady(string? name, Guid? subTab, string role = "Director")
    {
        Guid eventId = Guid.NewGuid();
        return RenderPage(role,
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = RoundRobinResource(name, subTab) }),
            TreeHandler(eventId), GroupsHandler(eventId));
    }

    [Fact]
    public void RedirectToNoAccess_WhenTheSignedInUserHoldsNoRoleClaim_ForOnParametersSetAsync()
    {
        Services.AddSingleton(ApiClientTestFactory.CreateEventClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreateGroupClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinGroupClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinGridClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreatePlacementClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        Services.AddSingleton(ApiClientTestFactory.CreateRoundRobinBreakClient(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
        this.AddAuthorization().SetAuthorized("user-1");

        Render<RoundRobinDetail>(parameters => parameters.Add(c => c.EventId, Guid.NewGuid()).Add(c => c.RoundRobinId, RoundRobinId));

        Assert.EndsWith("Account/NoAccess", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheTitleTimingLineAndEverySessionTimeInTheGridHeaders_ForReady()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderReady("Saturday Rotation", SubTabId);

        Assert.Equal("Saturday Rotation", cut.Find("h1").TextContent);
        Assert.Contains("4 SESSIONS · 40 MIN + 5 MIN CHANGEOVER · 9:00 – 11:55 AM", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(
            ["GROUP", "SESSION 1 9:00–9:40", "SESSION 2 9:45–10:25", "SESSION 3 10:30–11:10", "SESSION 4 11:15–11:55"],
            cut.FindAll("[role=columnheader]").Select(h => System.Text.RegularExpressions.Regex.Replace(h.TextContent, @"\s+", " ").Trim()));
    }

    [Fact]
    public void ShowTheStationsPanelWithItsStationsAndTheFooter_ForReady()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderReady(null, SubTabId);

        Assert.Equal("Stations", cut.Find(".rrd-participation h2").TextContent);
        Assert.Contains("1 of 2 Sections", cut.Find(".rrd-participation").TextContent, StringComparison.Ordinal);
        Assert.Contains("Canoeing", cut.Find(".rrp-list").TextContent, StringComparison.Ordinal);
        Assert.Contains("Stations and Groups save as you add or remove them. There's no Save button.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("The rotation grid is added in a later step.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheComputedGridBelowThePanels_ForReady()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderReady(null, SubTabId);

        Assert.Equal(["Den 1"], cut.FindAll("[role=rowheader]").Select(h => h.TextContent.Trim()));
        Assert.Equal(["Canoeing", "Canoeing", "Canoeing", "Canoeing"], cut.FindAll("[role=cell]").Select(c => c.TextContent.Trim()));
        Assert.True(cut.Markup.IndexOf("rrd-participation", StringComparison.Ordinal) < cut.Markup.IndexOf("Rotation grid", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "You don't have access to this Round Robin")]
    [InlineData(HttpStatusCode.NotFound, "Round Robin not found")]
    public void ShowTheMatchingPanel_WhenTheGridReadIsRefused_ForOnParametersSetAsync(HttpStatusCode status, string expected)
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = RoundRobinResource(null, SubTabId) }),
            TreeHandler(eventId), GroupsHandler(eventId), gridHandler: GridHandler(status));

        Assert.Contains(expected, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheUnavailablePanel_WhenTheGridReadThrows_ForOnParametersSetAsync()
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = RoundRobinResource(null, SubTabId) }),
            TreeHandler(eventId), GroupsHandler(eventId), gridHandler: StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError));

        Assert.Contains("Something went wrong loading this Round Robin", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheGroupsPanelBesideTheStationsPanel_ForReady()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderReady(null, SubTabId);

        IReadOnlyList<string> headings = [.. cut.FindAll(".rrd-participation h2").Select(h => h.TextContent)];
        Assert.Equal(["Stations", "Groups"], headings);
        Assert.Contains("1 of 2 Groups", cut.Find(".rrd-participation").TextContent, StringComparison.Ordinal);
        Assert.Equal(["Den 1"], cut.FindAll(".rrp-list")[1].QuerySelectorAll(".rrp-name").Select(n => n.TextContent.Trim()));
    }

    [Fact]
    public void ShowTheDeniedPanel_WhenTheParticipationReadIsForbidden_ForOnParametersSetAsync()
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = RoundRobinResource(null, SubTabId) }),
            TreeHandler(eventId), GroupsHandler(eventId, HttpStatusCode.Forbidden));

        Assert.Contains("You don't have access to this Round Robin", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadRotation_WhenTheRoundRobinHasNoName_ForReady() =>
        Assert.Equal("Rotation", RenderReady(null, SubTabId).Find("h1").TextContent);

    [Theory]
    [InlineData(true, "DAY ACTIVITIES › ROUND ROBIN")]
    [InlineData(false, "DAY ACTIVITIES")]
    public void NameTheOwningScreenInTheBreadcrumb_ForReady(bool onSubTab, string expected) =>
        Assert.Contains(expected, RenderReady(null, onSubTab ? SubTabId : null).Markup, StringComparison.Ordinal);

    [Fact]
    public void ShowTheDeniedPanel_WhenTheEventReadIsForbidden_ForOnParametersSetAsync()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound), StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound));

        Assert.Contains("You don't have access", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheDeniedPanel_WhenTheRoundRobinReadIsForbidden_ForOnParametersSetAsync()
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden), TreeHandler(eventId));

        Assert.Contains("You don't have access to this Round Robin", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowNotFound_WhenTheRoundRobinDoesNotExist_ForOnParametersSetAsync()
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound), TreeHandler(eventId));

        Assert.Contains("Round Robin not found", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowNotFound_WhenTheRoundRobinsTabIsNotInThisEvent_ForOnParametersSetAsync()
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = RoundRobinResource(null, null) }),
            TreeHandler(eventId, withTab: false));

        Assert.Contains("Round Robin not found", cut.Markup, StringComparison.Ordinal);
    }

    /// <remarks>Opening the dialog from this page can't be driven here: its inputs sit under the page's <c>RadzenComponents</c>, and bUnit rejects the two interactive render modes. <see cref="RoundRobinTimingDialogShould"/> covers the dialog and the E2E scenarios cover the page flow.</remarks>
    [Fact]
    public void OfferEditNameAndTiming_ForReady() =>
        Assert.Contains(RenderReady(null, null).FindAll("button"), b => b.TextContent.Trim() == "Edit name & timing");

    [Fact]
    public void ShowTheUnavailablePanel_WhenTheStoreThrows_ForOnParametersSetAsync()
    {
        Guid eventId = Guid.NewGuid();
        IRenderedComponent<RoundRobinDetail> cut = RenderPage(
            "Director", StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")), TreeHandler(eventId));

        Assert.Contains("Something went wrong loading this Round Robin", cut.Markup, StringComparison.Ordinal);
    }

    // --- Breaks (P7-18, #247; wireframe 7d) ---

    private static HttpMessageHandler SnackBreak() => StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new
    {
        data = new[]
        {
            new
            {
                type = "roundRobinBreaks", id = Guid.NewGuid().ToString(),
                attributes = new { eventId = Guid.NewGuid(), roundRobinId = RoundRobinId, afterSession = 2, minutes = 30, label = "Snack break" }
            }
        }
    });

    private IRenderedComponent<RoundRobinDetail> RenderWithBreak(int? breaksNotSaved = null)
    {
        Guid eventId = Guid.NewGuid();
        return RenderPage("Director",
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(eventId) }),
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = RoundRobinResource(null, SubTabId) }),
            TreeHandler(eventId), breaksHandler: SnackBreak(), breaksNotSaved: breaksNotSaved);
    }

    [Fact]
    public void NameEachBreakInTheCaptionAndMoveTheEnd_ForReady()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderWithBreak();

        Assert.Contains(
            "4 SESSIONS · 40 MIN + 5 MIN CHANGEOVER · 9:00 AM – 12:20 PM · SNACK BREAK 10:25–10:55",
            cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void WarnHowManyBreaksWereNotSaved_WhenTheQueryCarriesACount()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderWithBreak(2);

        Assert.Contains(
            "The Round Robin was created, but 2 breaks weren't saved. Add them from Edit name & timing.",
            cut.Find(".rz-alert").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void SaySingularWhenOneBreakWasNotSaved()
    {
        IRenderedComponent<RoundRobinDetail> cut = RenderWithBreak(1);

        Assert.Contains("1 break wasn't saved. Add it from Edit name & timing.", cut.Find(".rz-alert").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowNoBreakWarning_WhenTheQueryHasNoCount()
    {
        Assert.DoesNotContain("weren't saved", RenderWithBreak().Markup, StringComparison.Ordinal);
    }
}
