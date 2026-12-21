using Microsoft.Playwright;
using VirtualLeadersGuide.Identity.Contracts;

namespace VirtualLeadersGuide.E2E.Tests;

/// <remarks>
/// Covers P7-2 (#146), naming an Event's Groups, and P7-4 (#148), renaming one. Groups cascade-delete with their
/// Event, so <see cref="E2ETestBase.TrackEvent"/> alone covers cleanup (ADR-0039). The duplicate scenarios are the
/// one place the case-insensitive rule meets SQL Server rather than the Api tests' SQLite.
/// </remarks>
public class GroupManagementScenarios : E2ETestBase
{
    [Fact(DisplayName = "Given an Event, when an Admin adds a Group from the Event's Groups button, then it is confirmed and the field clears")]
    public async Task GivenAnEvent_WhenAnAdminAddsAGroupFromTheEventsGroupsButton_ThenItIsConfirmedAndTheFieldClears() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Group Host");

            await Page.GotoAsync(EventEditorUrl(eventId));
            await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Groups" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(GroupsUrl(eventId), InteractiveUrl());

            await AddGroupAsync("Den 1");

            await ExpectGroupAddedAsync();
        });

    [Fact(DisplayName = "Given an Event, when an Admin adds Den 2 then Den 1, then the list shows them in that order, and still does after a reload")]
    public async Task GivenAnEvent_WhenAnAdminAddsDen2ThenDen1_ThenTheListShowsThemInThatOrderAndStillDoesAfterAReload() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Group Order Host");

            await Page.GotoAsync(GroupsUrl(eventId));
            await Expect(Page.GetByText("No Groups yet")).ToBeVisibleAsync(InteractiveVisible());

            await AddGroupAsync("Den 2");
            await ExpectGroupAddedAsync();
            await AddGroupAsync("Den 1");
            await Expect(Page.GetByText("2 GROUPS")).ToBeVisibleAsync(InteractiveVisible());

            await ExpectGroupListAsync(["Den 2", "Den 1"]);

            await Page.ReloadAsync();

            await ExpectGroupListAsync(["Den 2", "Den 1"]);
        });

    [Fact(DisplayName = "Given an Event with a Group, when an Admin adds the same name in a different case, then they are told it already exists")]
    public async Task GivenAnEventWithAGroup_WhenAnAdminAddsTheSameNameInADifferentCase_ThenTheyAreToldItAlreadyExists() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Duplicate Group Host");

            await Page.GotoAsync(GroupsUrl(eventId));
            await AddGroupAsync("Den 4");
            await ExpectGroupAddedAsync();

            await AddGroupAsync("den 4");

            await Expect(Page.GetByRole(AriaRole.Alert).Filter(new LocatorFilterOptions { HasText = "already a Group" }))
                .ToContainTextAsync("“den 4” is already a Group on this Event.", InteractiveContainText());
            await Expect(Page.Locator("#Name")).ToHaveValueAsync("den 4");
        });

    [Fact(DisplayName = "Given a Director assigned to an Event, when they add a Group, then it is confirmed and listed")]
    public async Task GivenADirectorAssignedToAnEvent_WhenTheyAddAGroup_ThenItIsConfirmedAndListed() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Director Group Host");
            await SignOutAsync();

            await CreateAndSignInDirectorAsync(eventId);

            await Page.GotoAsync(GroupsUrl(eventId));
            await AddGroupAsync("Webelos Patrol");

            await ExpectGroupAddedAsync();
            await ExpectGroupListAsync(["Webelos Patrol"]);
        });

    [Fact(DisplayName = "Given a Director not assigned to an Event, when navigating directly to its Groups, then they are denied")]
    public async Task GivenADirectorNotAssignedToAnEvent_WhenNavigatingDirectlyToItsGroups_ThenTheyAreDenied() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid assignedEventId, _) = await CreateEventAsync("Assigned For Groups");
            (Guid unassignedEventId, _) = await CreateEventAsync("Unassigned For Groups");
            await SignOutAsync();

            await CreateAndSignInDirectorAsync(assignedEventId);

            await Page.GotoAsync(GroupsUrl(unassignedEventId));

            await Expect(Page.GetByText("You don't have access to this Event")).ToBeVisibleAsync(InteractiveVisible());
        });

    [Fact(DisplayName = "Given an Event with Den 1, when an Admin renames it to Den 5, then it is confirmed and the list shows Den 5, still after a reload")]
    public async Task GivenAnEventWithDen1_WhenAnAdminRenamesItToDen5_ThenItIsConfirmedAndTheListShowsDen5StillAfterAReload() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Rename Group Host");

            await Page.GotoAsync(GroupsUrl(eventId));
            await AddGroupAsync("Den 1");
            await ExpectGroupAddedAsync();

            await RenameGroupAsync("Den 1", "Den 5");

            await Expect(Page.GetByText("Group renamed").First).ToBeVisibleAsync(InteractiveVisible());
            await ExpectGroupListAsync(["Den 5"]);

            await Page.ReloadAsync();

            await ExpectGroupListAsync(["Den 5"]);
        });

    [Fact(DisplayName = "Given an Event with Den 3 and Den 4, when an Admin renames Den 3 to den 4, then they are told it already exists and the editor keeps den 4")]
    public async Task GivenAnEventWithDen3AndDen4_WhenAnAdminRenamesDen3ToLowerCaseDen4_ThenTheyAreToldItAlreadyExistsAndTheEditorKeepsIt() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Rename Duplicate Host");

            await Page.GotoAsync(GroupsUrl(eventId));
            await AddGroupAsync("Den 3");
            await ExpectGroupAddedAsync();
            await AddGroupAsync("Den 4");
            await Expect(Page.GetByText("2 GROUPS")).ToBeVisibleAsync(InteractiveVisible());

            await RenameGroupAsync("Den 3", "den 4");

            await Expect(Page.GetByRole(AriaRole.Alert).Filter(new LocatorFilterOptions { HasText = "already a Group" }))
                .ToContainTextAsync("“den 4” is already a Group on this Event.", InteractiveContainText());
            await Expect(RenameField("Den 3")).ToHaveValueAsync("den 4", InteractiveValue());
        });

    [Fact(DisplayName = "Given a Director assigned to an Event with a Group, when they rename it, then it is confirmed and listed")]
    public async Task GivenADirectorAssignedToAnEventWithAGroup_WhenTheyRenameIt_ThenItIsConfirmedAndListed() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Director Rename Host");
            await SignOutAsync();

            await CreateAndSignInDirectorAsync(eventId);

            await Page.GotoAsync(GroupsUrl(eventId));
            await AddGroupAsync("Webelos Patrol");
            await ExpectGroupAddedAsync();

            await RenameGroupAsync("Webelos Patrol", "Webelos Den");

            await Expect(Page.GetByText("Group renamed").First).ToBeVisibleAsync(InteractiveVisible());
            await ExpectGroupListAsync(["Webelos Den"]);
        });

    private async Task AddGroupAsync(string name)
    {
        await Page.Locator("#Name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Add group" }).ClickAsync();
    }

    /// <remarks>Opens the row's editor, which names its field for the Group's current name, and saves.</remarks>
    private async Task RenameGroupAsync(string oldName, string newName)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Rename {oldName}", Exact = true }).ClickAsync();
        await RenameField(oldName).FillAsync(newName);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save", Exact = true }).ClickAsync();
    }

    private ILocator RenameField(string groupName) =>
        Page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = $"Rename {groupName}", Exact = true });

    /// <remarks>Waits for the field to empty as well as the toast, since that is the last thing a successful add does.</remarks>
    private async Task ExpectGroupAddedAsync()
    {
        await Expect(Page.GetByText("Group added").First).ToBeVisibleAsync(InteractiveVisible());
        await Expect(Page.Locator("#Name")).ToHaveValueAsync(string.Empty, InteractiveValue());
    }

    /// <remarks>
    /// Scoped to the list's own label, so the site's navigation lists can't be mistaken for Groups, and to each row's
    /// name, since a row's own text also holds its Rename button.
    /// </remarks>
    private async Task ExpectGroupListAsync(string[] names) =>
        await Expect(Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Groups" }).Locator(".grp-name"))
            .ToHaveTextAsync(names, new LocatorAssertionsToHaveTextOptions { Timeout = InteractiveTimeoutMs });

    private string GroupsUrl(Guid eventId) => new Uri(Fixture.WebBaseUrl, $"dashboard/events/{eventId}/groups").ToString();

    /// <remarks>Kept local, not shared, matching <see cref="ActivityManagementScenarios"/>' own copy.</remarks>
    private async Task<IdentityUserDto> CreateAndSignInDirectorAsync(Guid eventId)
    {
        IdentityUserDto director = await CreateTrackedUserAsync("e2e-director", CancellationToken.None);
        await Fixture.IdentityApi.GrantDirectorAsync(director.Id, eventId, CancellationToken.None);

        await new LoginPage(Page).SignInAsync(Fixture.WebBaseUrl, director.Email!, TestCredentials.KnownPassword);
        return director;
    }
}
