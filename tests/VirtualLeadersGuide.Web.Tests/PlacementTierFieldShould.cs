using Bunit;
using Microsoft.AspNetCore.Components;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Components.Shared;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>
/// Covers <see cref="PlacementTierField"/>'s value staying in its input (#268). A parent re-renders the field with
/// the value it was just given, which is what every Placement form does, and that re-render is what used to wipe the
/// text. <c>RadzenAutoComplete</c> is driven as a plain input (<c>Find("#...").Change(...)</c>), as in
/// <see cref="ActivityPlacementBuilderShould"/>: bUnit can't click a Radzen popup item, so the E2E scenarios
/// (<c>InfoPagePlacementScenarios</c>, <c>PlacementManagementScenarios</c>) cover picking from the popup.
/// </remarks>
public class PlacementTierFieldShould : BunitContext
{
    private static readonly IReadOnlyList<TierOption> Morning = [new TierOption("Morning", 2)];

    public PlacementTierFieldShould()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void KeepTheTextInTheInput_WhenTheParentRendersItBackWithTheNewValue_ForRender()
    {
        string? latest = null;
        IRenderedComponent<PlacementTierField> cut = RenderField(v => latest = v);

        cut.Find("#PlacementTab").Change("Morning");
        cut.Render(p => p.Add(c => c.Value, latest));

        Assert.Equal("Morning", latest);
        Assert.Equal("Morning", cut.Find("#PlacementTab").GetAttribute("value"));
    }

    [Fact]
    public void KeepTheTextInTheInput_WhenTheParentRendersNewListsOfTheSameChoices_ForRender()
    {
        string? latest = null;
        IRenderedComponent<PlacementTierField> cut = RenderField(v => latest = v);
        cut.Find("#PlacementTab").Change("Morning");

        cut.Render(p => p
            .Add(c => c.Value, latest)
            .Add(c => c.Options, new List<TierOption> { new("Morning", 2) }));

        Assert.Equal("Morning", cut.Find("#PlacementTab").GetAttribute("value"));
    }

    private IRenderedComponent<PlacementTierField> RenderField(Action<string?> onChanged) =>
        Render<PlacementTierField>(p => p
            .Add(c => c.Label, "Tab")
            .Add(c => c.Name, "PlacementTab")
            .Add(c => c.Noun, "tab")
            .Add(c => c.Options, Morning)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, onChanged)));
}
