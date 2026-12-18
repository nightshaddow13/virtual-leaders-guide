using Microsoft.Playwright;
using VirtualLeadersGuide.Identity.Contracts;

namespace VirtualLeadersGuide.E2E.Tests;

/// <remarks>
/// Covers P7-2 (#146), naming an Event's Groups. Groups cascade-delete with their Event, so
/// <see cref="E2ETestBase.TrackEvent"/> alone covers cleanup (ADR-0039). The duplicate scenario is the one place
/// the case-insensitive rule meets SQL Server rather than the Api tests' SQLite.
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

    [Fact(DisplayName = "Given a Director assigned to an Event, when they add a Group, then it is confirmed")]
    public async Task GivenADirectorAssignedToAnEvent_WhenTheyAddAGroup_ThenItIsConfirmed() =>
        await RunAsync(async () =>
        {
            await SignInAsAdminAsync();
            (Guid eventId, _) = await CreateEventAsync("Director Group Host");
            await SignOutAsync();

            await CreateAndSignInDirectorAsync(eventId);

            await Page.GotoAsync(GroupsUrl(eventId));
            await AddGroupAsync("Webelos Patrol");

            await ExpectGroupAddedAsync();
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

    private async Task AddGroupAsync(string name)
    {
        await Page.Locator("#Name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Add group" }).ClickAsync();
    }

    /// <remarks>Waits for the field to empty as well as the toast, since that is the last thing a successful add does.</remarks>
    private async Task ExpectGroupAddedAsync()
    {
        await Expect(Page.GetByText("Group added").First).ToBeVisibleAsync(InteractiveVisible());
        await Expect(Page.Locator("#Name")).ToHaveValueAsync(string.Empty, InteractiveValue());
    }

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
