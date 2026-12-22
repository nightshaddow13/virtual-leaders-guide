using Bunit;
using Microsoft.AspNetCore.Components;
using Radzen.Blazor;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>
/// bUnit coverage of <see cref="ParticipationPanel"/> (P7-10, #154) on its own, with the writes as delegates: what a row
/// shows, and how each <see cref="ParticipationWriteOutcome"/> plays out. <see cref="RoundRobinStationsPanelShould"/> and
/// <see cref="RoundRobinGroupsPanelShould"/> cover it again through their clients.
/// </remarks>
public class ParticipationPanelShould : BunitContext
{
    private static readonly ParticipationOption Den1 = new(Guid.NewGuid(), "Den 1");

    private int _changed;
    private int _stale;
    private int _denied;

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public ParticipationPanelShould() => JSInterop.Mode = JSRuntimeMode.Loose;

    private IRenderedComponent<ParticipationPanel> RenderPanel(
        IReadOnlyList<ParticipationRow>? rows = null,
        IReadOnlyList<ParticipationOption>? addable = null,
        Func<Guid, Task<ParticipationWriteOutcome>>? add = null,
        Func<Guid, Task<ParticipationWriteOutcome>>? remove = null,
        bool hasNone = false,
        bool allAdded = false) =>
        Render<ParticipationPanel>(parameters => parameters
            .Add(p => p.Title, "Groups")
            .Add(p => p.Summary, "0 of 1 Groups")
            .Add(p => p.Rows, rows ?? [])
            .Add(p => p.Addable, addable ?? [Den1])
            .Add(p => p.HasNone, hasNone)
            .Add(p => p.AllAdded, allAdded)
            .Add(p => p.Empty, "Nothing to choose from.")
            .Add(p => p.Caption, "Order as added.")
            .Add(p => p.AddPlaceholder, "Add one…")
            .Add(p => p.AllAddedPlaceholder, "All added")
            .Add(p => p.AddLabel, "Pick one")
            .Add(p => p.Add, add ?? (_ => Task.FromResult(ParticipationWriteOutcome.Success)))
            .Add(p => p.Remove, remove ?? (_ => Task.FromResult(ParticipationWriteOutcome.Success)))
            .Add(p => p.InvalidMessage, "No longer addable.")
            .Add(p => p.DuplicateMessage, "Already taking part.")
            .Add(p => p.OnChanged, EventCallback.Factory.Create(this, () => _changed++))
            .Add(p => p.OnStale, EventCallback.Factory.Create(this, () => _stale++))
            .Add(p => p.OnDenied, EventCallback.Factory.Create(this, () => _denied++)));

    private static async Task SelectAsync(IRenderedComponent<ParticipationPanel> cut, Guid id)
    {
        IRenderedComponent<RadzenDropDown<Guid?>> dropDown = cut.FindComponent<RadzenDropDown<Guid?>>();
        await cut.InvokeAsync(() => dropDown.Instance.ValueChanged.InvokeAsync(id));
    }

    private static void ClickAdd(IRenderedComponent<ParticipationPanel> cut) =>
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Add").Click();

    [Fact]
    public void ShowAStripeAndDetailOnlyOnRowsThatHaveThem()
    {
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(rows:
        [
            new ParticipationRow(Guid.NewGuid(), 1, "Canoeing", "var(--vlg-dusk)", "2 Activities"),
            new ParticipationRow(Guid.NewGuid(), 2, "Den 1")
        ]);

        IReadOnlyList<AngleSharp.Dom.IElement> items = [.. cut.FindAll(".rrp-list li")];
        Assert.Single(items[0].QuerySelectorAll(".rrp-stripe"));
        Assert.Contains("· 2 Activities", items[0].TextContent);
        Assert.Empty(items[1].QuerySelectorAll(".rrp-stripe"));
        Assert.Empty(items[1].QuerySelectorAll(".rrp-detail"));
        Assert.Equal(["1", "2"], items.Select(li => li.QuerySelector(".rrp-position")!.TextContent));
    }

    [Fact]
    public void ShowTheEmptyMessageInPlaceOfThePicker_WhenThereIsNothingToChooseFrom()
    {
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(addable: [], hasNone: true);

        Assert.Contains("Nothing to choose from.", cut.Markup);
        Assert.Empty(cut.FindComponents<RadzenDropDown<Guid?>>());
    }

    [Fact]
    public void DisableThePickerAndShowItsOwnPlaceholder_WhenEverythingIsAlreadyAdded()
    {
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(addable: [], allAdded: true);

        Assert.True(cut.FindComponent<RadzenDropDown<Guid?>>().Instance.Disabled);
        Assert.Contains("All added", cut.Markup);
    }

    [Fact]
    public async Task PassTheChosenIdToAddAndRaiseChanged_WhenAddSucceeds()
    {
        Guid? added = null;
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(add: id =>
        {
            added = id;
            return Task.FromResult(ParticipationWriteOutcome.Success);
        });

        await SelectAsync(cut, Den1.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _changed));
        Assert.Equal(Den1.Id, added);
        Assert.Equal((0, 0), (_stale, _denied));
    }

    [Fact]
    public void PassTheRowsIdToRemoveAndRaiseChanged_WhenTheCrossIsClicked()
    {
        var row = new ParticipationRow(Guid.NewGuid(), 1, "Den 1");
        Guid? removed = null;
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(rows: [row], remove: id =>
        {
            removed = id;
            return Task.FromResult(ParticipationWriteOutcome.Success);
        });

        cut.Find("button[aria-label='Remove Den 1']").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _changed));
        Assert.Equal(row.Id, removed);
    }

    [Theory]
    [InlineData(ParticipationWriteOutcome.Invalid, "No longer addable.")]
    [InlineData(ParticipationWriteOutcome.AlreadyTakingPart, "Already taking part.")]
    public async Task RaiseStaleAndSayWhy_WhenTheAddIsRefused(ParticipationWriteOutcome outcome, string expectedMessage)
    {
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(add: _ => Task.FromResult(outcome));

        await SelectAsync(cut, Den1.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _stale));
        Assert.Contains(expectedMessage, cut.Markup);
        Assert.Equal((0, 0), (_changed, _denied));
    }

    [Fact]
    public async Task RaiseDenied_WhenTheWriteIsForbidden()
    {
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(add: _ => Task.FromResult(ParticipationWriteOutcome.Forbidden));

        await SelectAsync(cut, Den1.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _denied));
        Assert.Equal((0, 0), (_changed, _stale));
    }

    [Fact]
    public async Task ShowAnErrorAndRaiseNothing_WhenTheStoreIsUnreachable()
    {
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(
            add: _ => throw new RoundRobinDataUnavailableException("down", new HttpRequestException()));

        await SelectAsync(cut, Den1.Id);
        ClickAdd(cut);

        cut.WaitForAssertion(() => Assert.Contains("Something went wrong saving that.", cut.Markup));
        Assert.Equal((0, 0, 0), (_changed, _stale, _denied));
    }

    [Fact]
    public void DisableEveryControlWhileAWriteIsInFlight()
    {
        var gate = new TaskCompletionSource<ParticipationWriteOutcome>();
        IRenderedComponent<ParticipationPanel> cut = RenderPanel(
            rows: [new ParticipationRow(Guid.NewGuid(), 1, "Den 1")], remove: _ => gate.Task);

        cut.Find("button[aria-label='Remove Den 1']").Click();

        Assert.True(cut.Find("button[aria-label='Remove Den 1']").HasAttribute("disabled"));
        Assert.True(cut.FindComponent<RadzenDropDown<Guid?>>().Instance.Disabled);

        gate.SetResult(ParticipationWriteOutcome.Success);
        cut.WaitForAssertion(() => Assert.False(cut.Find("button[aria-label='Remove Den 1']").HasAttribute("disabled")));
    }

    [Fact]
    public async Task ClearTheChoice_WhenItIsNoLongerOffered()
    {
        IRenderedComponent<ParticipationPanel> cut = RenderPanel();
        await SelectAsync(cut, Den1.Id);
        Assert.False(cut.FindAll("button").First(b => b.TextContent.Trim() == "Add").HasAttribute("disabled"));

        cut.Render(parameters => parameters.Add(p => p.Addable, []));

        Assert.True(cut.FindAll("button").First(b => b.TextContent.Trim() == "Add").HasAttribute("disabled"));
    }
}
