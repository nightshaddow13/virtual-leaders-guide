using Microsoft.AspNetCore.Components;
using Radzen;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <remarks>
/// Wireframe 7b (P7-6, #150): a read-only list of every Tab and Sub Tab with one action per row. Tabs and Sub Tabs
/// aren't authored on their own (ADR-0072), so this is where a Round Robin is started - "+ Round Robin" opens
/// <see cref="RoundRobinTimingDialog"/>, "Open Round Robin" goes to <see cref="RoundRobinDetail"/>. Access is
/// <see cref="EventPageGate"/>'s job; the screens are read alongside it and only shown once it clears the viewer.
/// </remarks>
public partial class ScreenList
{
    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private ApiPlacementClient PlacementClient { get; set; } = default!;

    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Parameter]
    public Guid EventId { get; set; }

    private IReadOnlyList<ScreenRow> rows = [];
    private string? loadErrorMessage;

    /// <inheritdoc/>
    protected override Task OnParametersSetAsync() => LoadRowsAsync();

    /// <remarks>Caught here because an uncaught exception out of a lifecycle or Radzen callback crashes the whole circuit (ADR-0036).</remarks>
    private async Task LoadRowsAsync()
    {
        loadErrorMessage = null;
        try
        {
            rows = ScreenListModel.Build(await PlacementClient.GetTreeForEventAsync(EventId, CancellationToken.None));
        }
        catch (Exception ex) when (ex is ActivityDataUnavailableException or RoundRobinDataUnavailableException)
        {
            rows = [];
            loadErrorMessage = "Something went wrong loading screens. Try refreshing the page.";
        }
    }

    /// <remarks>
    /// The list is reloaded however the dialog closes: a Cancel after "already exists" should show the Round
    /// Robin someone else just made. A created one goes straight to its page.
    /// </remarks>
    private async Task CreateAsync(ScreenRow row, EventDto eventDto)
    {
        string title = row.Kind == ScreenKind.SubTab
            ? $"New Round Robin on {row.TabName} › {row.Name}"
            : $"New Round Robin on {row.Name}";

        dynamic? result = await DialogService.OpenAsync<RoundRobinTimingDialog>(
            title,
            new Dictionary<string, object?>
            {
                [nameof(RoundRobinTimingDialog.Screen)] = row,
                [nameof(RoundRobinTimingDialog.EventStartsAt)] = eventDto.StartsAt,
                [nameof(RoundRobinTimingDialog.EventEndsAt)] = eventDto.EndsAt
            },
            new DialogOptions { Width = "520px", CloseDialogOnOverlayClick = false });

        if (result is RoundRobinCreated created)
        {
            string notice = created.BreaksNotSaved > 0 ? $"?breaksNotSaved={created.BreaksNotSaved}" : "";
            NavigationManager.NavigateTo($"dashboard/events/{EventId}/round-robins/{created.Id}{notice}");
            return;
        }

        await LoadRowsAsync();
    }

    private void Open(ScreenRow row) =>
        NavigationManager.NavigateTo($"dashboard/events/{EventId}/round-robins/{row.RoundRobin!.Id}");
}
