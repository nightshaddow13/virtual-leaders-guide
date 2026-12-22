using System.Text.RegularExpressions;
using Microsoft.Playwright;
using VirtualLeadersGuide.Identity.Contracts;

namespace VirtualLeadersGuide.E2E.Tests;

/// <remarks>
/// Covers P7-6 (#150, create a Round Robin on a Tab/Sub Tab) through the real UI: Activities → Screens →
/// "+ Round Robin" → the minimal Round Robin page. Setup (the Event's dates, an Activity, a Placement) goes
/// through the UI too, and needs no tracked teardown - deleting the Event removes its Tiers, Placements and
/// Round Robins (<see cref="E2ETestBase.TrackEvent"/>). Tier names are Guid-suffixed. The Event runs three
/// days, so the dialog's default start is 9:00 AM on day 2 (2028-06-13) in the browser's timezone.
/// </remarks>
public class RoundRobinScenarios : E2ETestBase
{
    [Fact(DisplayName = "Given a Director on a Tab with Activities, when they create a Round Robin with the defaults, then they land on its page and the Screens row reads Open Round Robin")]
    public async Task GivenADirectorOnATabWithActivities_WhenTheyCreateARoundRobinWithTheDefaults_ThenTheyLandOnItsPage() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Round Robin Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);
            await SignOutAsync();
            await CreateAndSignInDirectorAsync(eventId);

            await OpenScreensAsync(eventId);
            await Expect(Row(tab)).ToContainTextAsync("1 Activity", InteractiveContainText());
            await OpenCreateDialogAsync(tab);
            await Expect(Page.Locator("#RoundRobinStartsAt")).ToHaveValueAsync("2028-06-13T09:00", InteractiveValue());
            await Expect(Page.Locator(".rrt-slots li")).ToHaveCountAsync(4, InteractiveCount());
            await Expect(Page.Locator(".rrt-slots li").First).ToContainTextAsync("9:00–9:40", InteractiveContainText());
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create Round Robin" }).ClickAsync();

            await Expect(Page).ToHaveURLAsync(new Regex($"/dashboard/events/{eventId}/round-robins/[0-9a-f-]{{36}}$"), InteractiveUrl());
            await Expect(Page.Locator("h1")).ToHaveTextAsync("Rotation", InteractiveText());
            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(4, InteractiveCount());
            await Expect(Page.Locator(".rrd-sessions li").Last).ToContainTextAsync("11:15–11:55", InteractiveContainText());

            await OpenScreensAsync(eventId);
            await Expect(Row(tab).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open Round Robin" })).ToBeVisibleAsync(InteractiveVisible());
            await Expect(Row(tab).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "+ Round Robin" })).ToHaveCountAsync(0, InteractiveCount());
        });

    [Fact(DisplayName = "Given a Round Robin on a Tab, when the Tab's last Activity is deleted, then the Screens page still lists the Tab as No Activities yet with Open Round Robin")]
    public async Task GivenARoundRobinOnATab_WhenItsLastActivityIsDeleted_ThenTheTabIsKeptAlive() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Keep Alive Host");
            string tab = Unique("Saturday");
            string activityName = await CreateAndPlaceActivityAsync(eventId, tab);
            await CreateRoundRobinAsync(eventId, tab);

            await Page.GotoAsync(new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/activities").ToString());
            await Row(activityName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete" }).ClickAsync();
            await Page.Locator(".rz-dialog")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete", Exact = true }).ClickAsync();
            await Expect(Row(activityName)).ToHaveCountAsync(0, InteractiveCount());

            await OpenScreensAsync(eventId);
            await Expect(Row(tab)).ToContainTextAsync("No Activities yet", InteractiveContainText());
            await Expect(Row(tab).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open Round Robin" })).ToBeVisibleAsync(InteractiveVisible());
        });

    [Fact(DisplayName = "Given a Tab that holds an InfoPage, when an Admin opens Screens, then the row says it holds an InfoPage and offers no Round Robin action")]
    public async Task GivenATabThatHoldsAnInfoPage_WhenTheAdminOpensScreens_ThenNoRoundRobinActionIsOffered() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("InfoPage Screen Host");
            string tab = Unique("About");
            await PlaceInfoPageAsync(eventId, tab);

            await OpenScreensAsync(eventId);

            await Expect(Row(tab)).ToContainTextAsync("Holds an InfoPage", InteractiveContainText());
            await Expect(Row(tab).GetByRole(AriaRole.Button)).ToHaveCountAsync(0, InteractiveCount());
        });

    [Fact(DisplayName = "Given an Event ending at 5 PM, when an Admin starts a Round Robin so late its last session runs past the end, then the dialog explains and creates nothing")]
    public async Task GivenAnEventWithAnEnd_WhenARoundRobinRunsPastIt_ThenTheDialogExplainsAndCreatesNothing() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Fit Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);

            await OpenScreensAsync(eventId);
            await OpenCreateDialogAsync(tab);
            await Page.Locator("#RoundRobinStartsAt").FillAsync("2028-06-14T16:00");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create Round Robin" }).ClickAsync();

            await Expect(Page.Locator(".rz-dialog [role=alert]")).ToContainTextAsync("after the Event ends", InteractiveContainText());
            await Expect(Page).ToHaveURLAsync(new Regex("/screens$"), InteractiveUrl());
        });

    [Fact(DisplayName = "Given the create dialog, when the Sessions stepper reaches 6 or a larger number is typed, then plus is disabled and the count stays at 6")]
    public async Task GivenTheCreateDialog_WhenTheSessionCountPassesSix_ThenItStaysAtSix() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Cap Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);

            await OpenScreensAsync(eventId);
            await OpenCreateDialogAsync(tab);
            ILocator more = Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "More sessions" });
            await more.ClickAsync();
            await more.ClickAsync();
            await Expect(Page.Locator("#RoundRobinSessionCount")).ToHaveValueAsync("6", InteractiveValue());
            await Expect(more).ToBeDisabledAsync(new LocatorAssertionsToBeDisabledOptions { Timeout = InteractiveTimeoutMs });

            await Page.Locator("#RoundRobinSessionCount").FillAsync("7");
            await Page.Locator("#RoundRobinSessionCount").PressAsync("Tab");

            await Expect(Page.Locator("#RoundRobinSessionCount")).ToHaveValueAsync("6", InteractiveValue());
            await Expect(Page.Locator(".rrt-slots li")).ToHaveCountAsync(6, InteractiveCount());
        });

    [Fact(DisplayName = "Given a Round Robin on a Tab, when an Admin places an InfoPage on that Tab, then it is rejected because the screen shows Activities")]
    public async Task GivenARoundRobinOnATab_WhenAnInfoPageIsPlacedThere_ThenItIsRejected() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Screen Exclusion Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);
            await CreateRoundRobinAsync(eventId, tab);

            await PlaceInfoPageAsync(eventId, tab, expectRejection: true);

            await Expect(Page.GetByText($"{tab} already shows Activities")).ToBeVisibleAsync(InteractiveVisible());
        });

    [Fact(DisplayName = "Given a Round Robin, when a Director edits its name, start and session count, then the page shows the new heading and Session times")]
    public async Task GivenARoundRobin_WhenADirectorEditsItsNameStartAndSessionCount_ThenThePageShowsTheNewTiming() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Edit Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);
            await CreateRoundRobinAsync(eventId, tab);
            await SignOutAsync();
            await CreateAndSignInDirectorAsync(eventId);
            await OpenScreensAsync(eventId);
            await Row(tab).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open Round Robin" }).ClickAsync();
            await Expect(Page.Locator("h1")).ToHaveTextAsync("Rotation", InteractiveText());

            await OpenEditDialogAsync();
            await Page.Locator("#RoundRobinName").FillAsync("Saturday Rotation");
            await Page.Locator("#RoundRobinStartsAt").FillAsync("2028-06-13T10:00");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Fewer sessions" }).ClickAsync();
            await Expect(Page.Locator(".rz-dialog .rrt-reduction")).ToContainTextAsync("removes Session 4", InteractiveContainText());
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();

            await Expect(Page.Locator("h1")).ToHaveTextAsync("Saturday Rotation", InteractiveText());
            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(3, InteractiveCount());
            await Expect(Page.Locator(".rrd-sessions li").First).ToContainTextAsync("10:00–10:40", InteractiveContainText());
            await Page.ReloadAsync();
            await Expect(Page.Locator("h1")).ToHaveTextAsync("Saturday Rotation", InteractiveText());
            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(3, InteractiveCount());
        });

    [Fact(DisplayName = "Given a Round Robin, when its edit would run past the Event's end, then the dialog explains and nothing is saved")]
    public async Task GivenARoundRobin_WhenItsEditRunsPastTheEvent_ThenTheDialogExplainsAndSavesNothing() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Edit Fit Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);
            await CreateRoundRobinAsync(eventId, tab);

            await OpenEditDialogAsync();
            await Page.Locator("#RoundRobinStartsAt").FillAsync("2028-06-14T16:00");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();

            await Expect(Page.Locator(".rz-dialog [role=alert]")).ToContainTextAsync("after the Event ends", InteractiveContainText());
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Cancel" }).ClickAsync();
            await Page.ReloadAsync();
            await Expect(Page.Locator(".rrd-sessions li").First).ToContainTextAsync("9:00–9:40", InteractiveContainText());
        });

    [Fact(DisplayName = "Given the edit dialog, when the Sessions stepper reaches 6 or a larger number is typed, then plus is disabled and the count stays at 6")]
    public async Task GivenTheEditDialog_WhenTheSessionCountPassesSix_ThenItStaysAtSix() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Edit Cap Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);
            await CreateRoundRobinAsync(eventId, tab);

            await OpenEditDialogAsync();
            ILocator more = Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "More sessions" });
            await more.ClickAsync();
            await more.ClickAsync();
            await Expect(Page.Locator("#RoundRobinSessionCount")).ToHaveValueAsync("6", InteractiveValue());
            await Expect(more).ToBeDisabledAsync(new LocatorAssertionsToBeDisabledOptions { Timeout = InteractiveTimeoutMs });

            await Page.Locator("#RoundRobinSessionCount").FillAsync("7");
            await Page.Locator("#RoundRobinSessionCount").PressAsync("Tab");

            await Expect(Page.Locator("#RoundRobinSessionCount")).ToHaveValueAsync("6", InteractiveValue());
            await Expect(Page.Locator(".rrt-slots li")).ToHaveCountAsync(6, InteractiveCount());
            await Expect(Page.Locator(".rz-dialog .rrt-reduction")).ToHaveCountAsync(0, InteractiveCount());
        });

    [Fact(DisplayName = "Given a Round Robin on a Tab with two Sections, when a Director adds both as Stations and removes one, then the other survives a reload")]
    public async Task GivenARoundRobinOnATabWithSections_WhenADirectorAddsTwoStationsAndRemovesOne_ThenTheRemainingStationSurvivesAReload() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Stations Host");
            string tab = Unique("Saturday");
            string canoeing = Unique("Canoeing"), fieldGames = Unique("Field Games");
            await CreateAndPlaceActivityAsync(eventId, tab, canoeing);
            await CreateAndPlaceActivityAsync(eventId, tab, fieldGames);
            await CreateRoundRobinAsync(eventId, tab);
            await SignOutAsync();
            await CreateAndSignInDirectorAsync(eventId);
            await OpenScreensAsync(eventId);
            await Row(tab).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open Round Robin" }).ClickAsync();
            await Expect(StationsPanel.Locator(".rrp-summary")).ToHaveTextAsync("0 of 2 Sections", InteractiveText());

            await AddStationAsync(canoeing);
            await AddStationAsync(fieldGames);
            await Expect(StationsPanel.Locator(".rrp-summary")).ToHaveTextAsync("2 of 2 Sections", InteractiveText());
            await Expect(StationsPanel.Locator(".rrp-list li")).ToHaveCountAsync(2, InteractiveCount());
            await Expect(StationsPanel.Locator(".rz-dropdown")).ToContainTextAsync("Every Section here is already a Station", InteractiveContainText());

            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Remove {canoeing}" }).ClickAsync();
            await Expect(StationsPanel.Locator(".rrp-list li")).ToHaveCountAsync(1, InteractiveCount());

            await Page.ReloadAsync();
            await Expect(StationsPanel.Locator(".rrp-summary")).ToHaveTextAsync("1 of 2 Sections", InteractiveText());
            await Expect(StationsPanel.Locator(".rrp-list li")).ToHaveCountAsync(1, InteractiveCount());
            await Expect(StationsPanel.Locator(".rrp-list")).ToContainTextAsync(fieldGames, InteractiveContainText());
        });

    [Fact(DisplayName = "Given two Tabs that each hold a Section, when a Director opens Add a Section on one Tab's Round Robin, then only that Tab's Section is offered")]
    public async Task GivenARoundRobinOnATab_WhenTheDirectorOpensAddASection_ThenOnlyThatScreensSectionsAreOffered() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Eligible Host");
            string tab = Unique("Saturday"), otherTab = Unique("Sunday");
            string mine = Unique("Canoeing"), theirs = Unique("Archery");
            await CreateAndPlaceActivityAsync(eventId, tab, mine);
            await CreateAndPlaceActivityAsync(eventId, otherTab, theirs);
            await CreateRoundRobinAsync(eventId, tab);

            await StationsPanel.Locator(".rz-dropdown").ClickAsync();

            await Expect(Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { Name = mine })).ToBeVisibleAsync(InteractiveVisible());
            await Expect(Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { Name = theirs })).ToHaveCountAsync(0, InteractiveCount());
        });
    [Fact(DisplayName = "Given the edit dialog, when a Break is added after Session 2, then the header shows the later end and the Break, and reopening shows it editable")]
    public async Task GivenARoundRobin_WhenABreakIsAdded_ThenTheHeaderNamesItAndItReopensEditable() =>
        await RunAsync(async () =>
        {
            await CreateRoundRobinForBreaksAsync("Break Host");

            await OpenEditDialogAsync();
            await AddBreakAsync("2", "30", "Snack break");
            await Expect(Page.Locator(".rz-dialog .rrt-slots")).ToContainTextAsync("Snack break · 10:25–10:55", InteractiveContainText());
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();

            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(5, InteractiveCount());
            await Expect(Page.Locator(".rz-text-overline").First).ToContainTextAsync("SNACK BREAK 10:25–10:55", InteractiveContainText());
            await Page.ReloadAsync();
            await OpenEditDialogAsync();
            await Expect(Page.Locator("#Break0Label")).ToHaveValueAsync("Snack break", InteractiveValue());
            await Expect(Page.Locator("#Break0Minutes")).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = InteractiveTimeoutMs });
            await Expect(Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Remove this break" })).ToHaveCountAsync(1, InteractiveCount());
        });

    [Fact(DisplayName = "Given a saved Break, when its length and label are changed, then the header shows the new end and the new label")]
    public async Task GivenASavedBreak_WhenItsLengthAndLabelAreChanged_ThenTheHeaderShowsThem() =>
        await RunAsync(async () =>
        {
            await CreateRoundRobinForBreaksAsync("Break Edit Host");
            await OpenEditDialogAsync();
            await AddBreakAsync("2", "30", "Snack break");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();
            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(5, InteractiveCount());

            await OpenEditDialogAsync();
            await Page.Locator("#Break0Minutes").FillAsync("45");
            await Page.Locator("#Break0Minutes").PressAsync("Tab");
            await Page.Locator("#Break0Label").FillAsync("Lunch");
            await Expect(Page.Locator(".rz-dialog .rrt-slots")).ToContainTextAsync("Lunch · 10:25–11:10", InteractiveContainText());
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();

            await Expect(Page.Locator(".rz-text-overline").First).ToContainTextAsync("LUNCH 10:25–11:10", InteractiveContainText());
            await Page.ReloadAsync();
            await OpenEditDialogAsync();
            await Expect(Page.Locator("#Break0Minutes")).ToHaveValueAsync("45", InteractiveValue());
            await Expect(Page.Locator("#Break0Label")).ToHaveValueAsync("Lunch", InteractiveValue());
        });

    [Fact(DisplayName = "Given a saved Break that only fits the Event while it is there, when it is removed and the sessions are lengthened in one save, then the save succeeds and the Break is gone")]
    public async Task GivenASavedBreak_WhenItIsRemovedAndTheSessionsLengthened_ThenTheSaveSucceedsAndTheBreakIsGone() =>
        await RunAsync(async () =>
        {
            await CreateRoundRobinForBreaksAsync("Break Remove Host");
            await OpenEditDialogAsync();
            await Page.Locator("#RoundRobinStartsAt").FillAsync("2028-06-14T13:00");
            await AddBreakAsync("2", "60", "Lunch");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();
            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(5, InteractiveCount());

            await OpenEditDialogAsync();
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Remove this break" }).ClickAsync();
            await Page.Locator("#RoundRobinSessionMinutes").FillAsync("44");
            await Page.Locator("#RoundRobinSessionMinutes").PressAsync("Tab");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();

            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(4, InteractiveCount());
            await Page.ReloadAsync();
            await Expect(Page.GetByText("Lunch")).ToHaveCountAsync(0, InteractiveCount());
            await OpenEditDialogAsync();
            await Expect(Page.Locator(".rz-dialog")).ToContainTextAsync("Breaks · none", InteractiveContainText());
            await Expect(Page.Locator("#RoundRobinSessionMinutes")).ToHaveValueAsync("44", InteractiveValue());
        });
    [Fact(DisplayName = "Given a Round Robin near the Event's end, when a Break pushes it past the end, then the dialog explains and nothing is saved")]
    public async Task GivenARoundRobin_WhenABreakRunsPastTheEvent_ThenTheDialogExplainsAndSavesNothing() =>
        await RunAsync(async () =>
        {
            await CreateRoundRobinForBreaksAsync("Break Fit Host");

            await OpenEditDialogAsync();
            await Page.Locator("#RoundRobinStartsAt").FillAsync("2028-06-14T13:00");
            await AddBreakAsync("2", "120", "Long lunch");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();

            await Expect(Page.Locator(".rz-dialog [role=alert]")).ToContainTextAsync("after the Event ends", InteractiveContainText());
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Cancel" }).ClickAsync();
            await Page.ReloadAsync();
            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(4, InteractiveCount());
            await Expect(Page.GetByText("Long lunch")).ToHaveCountAsync(0, InteractiveCount());
        });

    [Fact(DisplayName = "Given a saved Break after Session 2, when the Session count is lowered to 2, then the dialog warns and the Break is gone after saving")]
    public async Task GivenASavedBreak_WhenTheSessionCountIsLoweredBelowIt_ThenTheBreakGoesWithTheSession() =>
        await RunAsync(async () =>
        {
            await CreateRoundRobinForBreaksAsync("Break Prune Host");
            await OpenEditDialogAsync();
            await AddBreakAsync("2", "30", "Snack break");
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();
            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(5, InteractiveCount());

            await OpenEditDialogAsync();
            ILocator fewer = Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Fewer sessions" });
            await fewer.ClickAsync();
            await fewer.ClickAsync();
            await Expect(Page.Locator(".rz-dialog .rrt-reduction")).ToContainTextAsync("snack break after Session 2 goes with it", InteractiveContainText());
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save timing" }).ClickAsync();

            await Expect(Page.Locator(".rrd-sessions li")).ToHaveCountAsync(2, InteractiveCount());
            await OpenEditDialogAsync();
            await Expect(Page.Locator(".rz-dialog")).ToContainTextAsync("Breaks · none", InteractiveContainText());
        });

    private async Task AddBreakAsync(string after, string minutes, string label)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "+ Add a break" }).ClickAsync();
        await Page.Locator("#Break0After").SelectOptionAsync(after);
        await Page.Locator("#Break0Minutes").FillAsync(minutes);
        await Page.Locator("#Break0Minutes").PressAsync("Tab");
        await Page.Locator("#Break0Label").FillAsync(label);
    }

    private async Task<string> CreateRoundRobinForBreaksAsync(string label)
    {
        await SignInAsAdminAsync();
        (Guid eventId, _) = await CreateEventWithDatesAsync(label);
        string tab = Unique("Saturday");
        await CreateAndPlaceActivityAsync(eventId, tab);
        await CreateRoundRobinAsync(eventId, tab);
        return tab;
    }


    [Fact(DisplayName = "Given a Round Robin and an Event with three Groups, when a Director adds two Groups and removes one, then the other survives a reload")]
    public async Task GivenARoundRobinAndAnEventWithThreeGroups_WhenADirectorAddsTwoGroupsAndRemovesOne_ThenTheRemainingGroupSurvivesAReload() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("Groups Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);
            await CreateRoundRobinAsync(eventId, tab);
            string roundRobinUrl = Page.Url;
            string den1 = Unique("Den 1"), den2 = Unique("Den 2");
            await CreateGroupAsync(eventId, den1);
            await CreateGroupAsync(eventId, den2);
            await CreateGroupAsync(eventId, Unique("Den 3"));
            await SignOutAsync();
            await CreateAndSignInDirectorAsync(eventId);
            await Page.GotoAsync(roundRobinUrl);
            await Expect(GroupsPanel.Locator(".rrp-summary")).ToHaveTextAsync("0 of 3 Groups", InteractiveText());

            await AddGroupToRoundRobinAsync(den1);
            await AddGroupToRoundRobinAsync(den2);
            await Expect(GroupsPanel.Locator(".rrp-summary")).ToHaveTextAsync("2 of 3 Groups", InteractiveText());
            await Expect(GroupsPanel.Locator(".rrp-list li")).ToHaveCountAsync(2, InteractiveCount());

            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Remove {den1}" }).ClickAsync();
            await Expect(GroupsPanel.Locator(".rrp-list li")).ToHaveCountAsync(1, InteractiveCount());

            await Page.ReloadAsync();
            await Expect(GroupsPanel.Locator(".rrp-summary")).ToHaveTextAsync("1 of 3 Groups", InteractiveText());
            await Expect(GroupsPanel.Locator(".rrp-list li")).ToHaveCountAsync(1, InteractiveCount());
            await Expect(GroupsPanel.Locator(".rrp-list")).ToContainTextAsync(den2, InteractiveContainText());
        });

    [Fact(DisplayName = "Given an Event with no Groups, when a Director opens its Round Robin, then the Groups panel says so and links to the Groups screen")]
    public async Task GivenAnEventWithNoGroups_WhenTheDirectorOpensTheRoundRobin_ThenTheGroupsPanelLinksToTheGroupsScreen() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventWithDatesAsync("No Groups Host");
            string tab = Unique("Saturday");
            await CreateAndPlaceActivityAsync(eventId, tab);
            await CreateRoundRobinAsync(eventId, tab);
            await SignOutAsync();
            await CreateAndSignInDirectorAsync(eventId);
            await OpenScreensAsync(eventId);
            await Row(tab).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open Round Robin" }).ClickAsync();

            await Expect(GroupsPanel).ToContainTextAsync("This Event has no Groups yet", InteractiveContainText());
            await GroupsPanel.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Groups screen" }).ClickAsync();

            await Expect(Page).ToHaveURLAsync(new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/groups").ToString(), InteractiveUrl());
        });

    private static string Unique(string label) => $"e2e-{label} {Guid.NewGuid():n}";

    /// <remarks>The Stations and Groups panels are each a named region, so a locator can't match both.</remarks>
    private ILocator StationsPanel => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Stations" });

    /// <inheritdoc cref="StationsPanel"/>
    private ILocator GroupsPanel => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Groups" });

    /// <remarks>Adds a Group to the Event on its Groups screen, so it can then be chosen on a Round Robin.</remarks>
    private async Task CreateGroupAsync(Guid eventId, string name)
    {
        await Page.GotoAsync(new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/groups").ToString());
        await Page.Locator("#Name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Add group" }).ClickAsync();
        await Expect(Page.GetByText("Group added").First).ToBeVisibleAsync(InteractiveVisible());
    }

    /// <remarks>Picks <paramref name="group"/> in the Groups panel's dropdown and adds it, then waits for it to appear in the list.</remarks>
    private async Task AddGroupToRoundRobinAsync(string group)
    {
        int before = await GroupsPanel.Locator(".rrp-list li").CountAsync();
        await GroupsPanel.Locator(".rz-dropdown").ClickAsync();
        await Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { Name = group }).ClickAsync();
        await GroupsPanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add", Exact = true }).ClickAsync();
        await Expect(GroupsPanel.Locator(".rrp-list li")).ToHaveCountAsync(before + 1, InteractiveCount());
    }

    /// <remarks>Picks <paramref name="section"/> in the Stations panel's dropdown and adds it, then waits for it to appear in the list.</remarks>
    private async Task AddStationAsync(string section)
    {
        int before = await StationsPanel.Locator(".rrp-list li").CountAsync();
        await StationsPanel.Locator(".rz-dropdown").ClickAsync();
        await Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { Name = section }).ClickAsync();
        await StationsPanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add", Exact = true }).ClickAsync();
        await Expect(StationsPanel.Locator(".rrp-list li")).ToHaveCountAsync(before + 1, InteractiveCount());
    }

    /// <remarks>Opens the dialog on the Round Robin page the browser is already on.</remarks>
    private async Task OpenEditDialogAsync()
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Edit name & timing" }).ClickAsync();
        await Expect(Page.Locator(".rz-dialog")).ToContainTextAsync("Save timing", InteractiveContainText());
    }

    private string ScreensUrl(Guid eventId) => new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/screens").ToString();

    private async Task OpenScreensAsync(Guid eventId)
    {
        await Page.GotoAsync(ScreensUrl(eventId));
        await Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Screens" })).ToBeVisibleAsync(InteractiveVisible());
    }

    private async Task OpenCreateDialogAsync(string tab)
    {
        await Row(tab).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "+ Round Robin" }).ClickAsync();
        await Expect(Page.Locator(".rz-dialog")).ToContainTextAsync($"New Round Robin on {tab}", InteractiveContainText());
    }

    /// <remarks>Three days (June 12-14, 2028), so the dialog's default is 9:00 AM on day 2; the Event ends 5 PM on day 3.</remarks>
    private async Task<(Guid Id, string Name)> CreateEventWithDatesAsync(string label)
    {
        (Guid eventId, string name) = await CreateEventAsync(label);
        await Page.GotoAsync(EventEditorUrl(eventId));
        await Page.Locator("#StartsAt").FillAsync("2028-06-12T09:00");
        await Page.Locator("#EndsAt").FillAsync("2028-06-14T17:00");
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save changes" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Uri(Fixture.WebBaseUrl, "dashboard").ToString(), InteractiveUrl());
        return (eventId, name);
    }

    private async Task CreateRoundRobinAsync(Guid eventId, string tab)
    {
        await OpenScreensAsync(eventId);
        await OpenCreateDialogAsync(tab);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create Round Robin" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/round-robins/[0-9a-f-]{36}$"), InteractiveUrl());
    }

    /// <param name="eventId">The Event to create the Activity in.</param>
    /// <param name="tab">The Tab to place it under.</param>
    /// <param name="section">The Section to place it under, or <see langword="null"/> for none.</param>
    /// <returns>The Activity's name.</returns>
    private async Task<string> CreateAndPlaceActivityAsync(Guid eventId, string tab, string? section = null)
    {
        string name = Unique("Canoe Basics");
        await Page.GotoAsync(new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/activities/new").ToString());
        await Page.Locator("#Name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create activity" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/dashboard/events/{eventId}/activities/[0-9a-f-]{{36}}$"), InteractiveUrl());

        await Page.Locator("#PlacementTab").FillAsync(tab);
        await Page.Locator("#PlacementTab").PressAsync("Tab");
        if (section is not null)
        {
            await Page.Locator("#PlacementSection").FillAsync(section);
            await Page.Locator("#PlacementSection").PressAsync("Tab");
        }

        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Place it" }).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save changes" }).ClickAsync();
        await Expect(Page.Locator(".ptn-pending")).ToHaveCountAsync(0, InteractiveCount());
        return name;
    }

    /// <summary>Creates an InfoPage and tries to place it on <paramref name="tab"/>; on success lands on the Info pages list.</summary>
    private async Task PlaceInfoPageAsync(Guid eventId, string tab, bool expectRejection = false)
    {
        await Page.GotoAsync(new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/info-pages/new").ToString());
        await Page.Locator("#Title").FillAsync(Unique("Page"));
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create page" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"info-pages/[0-9a-f-]{36}$"), InteractiveUrl());
        await Expect(Page.Locator(".ipe-placement")).ToBeVisibleAsync(InteractiveVisible());

        await Page.Locator("#PlacementTab").FillAsync(tab);
        await Page.Locator("#PlacementTab").PressAsync("Tab");
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save changes" }).ClickAsync();
        if (!expectRejection)
        {
            await Expect(Page).ToHaveURLAsync(new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/info-pages").ToString(), InteractiveUrl());
        }
    }

    private async Task<IdentityUserDto> CreateAndSignInDirectorAsync(Guid eventId)
    {
        IdentityUserDto director = await CreateTrackedUserAsync("e2e-director", CancellationToken.None);
        await Fixture.IdentityApi.GrantDirectorAsync(director.Id, eventId, CancellationToken.None);

        await new LoginPage(Page).SignInAsync(Fixture.WebBaseUrl, director.Email!, TestCredentials.KnownPassword);
        return director;
    }
}
