using Microsoft.AspNetCore.Components;
using VirtualLeadersGuide.Web.Activities;

namespace VirtualLeadersGuide.Web.Components.Shared;

/// <summary>
/// One level of the Placement builder's autofill chain (P5-11, #96; wireframe turn 1e): existing choices with
/// usage counts, a "Create ‹name›" line when the typed text matches none, and a "did you mean" nudge when it
/// matches one only by case. The same component serves all four levels - Tab, Sub Tab, Section, Sub Section.
/// </summary>
public partial class PlacementTierField
{
    /// <summary>The visible label ("Tab", "Sub Tab", ...).</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = "";

    /// <summary>The input's <c>name</c>/<c>id</c> - what the label points at and what tests drive.</summary>
    [Parameter, EditorRequired]
    public string Name { get; set; } = "";

    /// <summary>The lowercase noun used in the create line ("tab", "sub tab", ...).</summary>
    [Parameter, EditorRequired]
    public string Noun { get; set; } = "";

    /// <summary>Placeholder shown while the input is empty.</summary>
    [Parameter]
    public string Placeholder { get; set; } = "Search or type a name";

    /// <summary>Whether this level must be filled - marks the label with an asterisk instead of "optional".</summary>
    [Parameter]
    public bool Required { get; set; }

    /// <summary>Whether the level is usable yet - a level stays locked until the level it depends on is filled.</summary>
    [Parameter]
    public bool Enabled { get; set; } = true;

    /// <summary>The text shown in place of the input while the level is locked ("pick a tab first").</summary>
    [Parameter]
    public string LockedHint { get; set; } = "";

    /// <summary>The typed or chosen text.</summary>
    [Parameter]
    public string? Value { get; set; }

    /// <summary>Raised on every change to <see cref="Value"/>.</summary>
    [Parameter]
    public EventCallback<string?> ValueChanged { get; set; }

    /// <summary>The existing choices at this level, already scoped to the level above.</summary>
    [Parameter]
    public IReadOnlyList<TierOption> Options { get; set; } = [];

    /// <summary>Replaces each choice's "N activities" note - the InfoPage picker says what already fills that screen (P5-24, #208). An empty string shows nothing.</summary>
    [Parameter]
    public Func<string, string>? Annotate { get; set; }

    /// <summary>The choice names handed to <c>RadzenAutoComplete</c>, replaced only when the names themselves change.</summary>
    /// <remarks>
    /// <c>RadzenAutoComplete</c> clears its value whenever its <c>Data</c> parameter gets a new reference, even one
    /// holding the same names (its <c>Data</c> setter writes the backing field directly, and current Radzen releases do
    /// the same). Building the list inline in the markup made a new one every render, so a pick or typed name was
    /// wiped from the input the moment the parent re-rendered with it (#268). Keeping one instance until the names
    /// change leaves the text in place. Remove this if Radzen stops resetting on an equal <c>Data</c>.
    /// </remarks>
    private List<string> optionNames = [];

    /// <inheritdoc/>
    /// <remarks>Rebuilds <see cref="optionNames"/> only when the names differ, so <c>Data</c> keeps its reference.</remarks>
    protected override void OnParametersSet()
    {
        List<string> names = Options.Select(o => o.Name).ToList();
        if (!names.SequenceEqual(optionNames))
        {
            optionNames = names;
        }
    }

    private string? NearDuplicate => PlacementTreeModel.NearDuplicateOf(Options, Value);

    /// <remarks>
    /// Typed text that matches no existing choice (ignoring case) - saving would create it. Shown as a plain
    /// line, never a selectable row, so Enter can only ever take an existing match (wireframe 1e-3: "the
    /// create row is always last, never preselected"). Adapted from the wireframe's in-popup row because
    /// <c>RadzenAutoComplete</c> has no slot for a non-item row.
    /// </remarks>
    private bool IsCreating =>
        !string.IsNullOrWhiteSpace(Value) && !Options.Any(o => PlacementPath.SameName(o.Name, Value.Trim()));

    private string CountText(string optionName)
    {
        if (Annotate is not null)
        {
            return Annotate(optionName);
        }

        int count = Options.FirstOrDefault(o => o.Name == optionName)?.ActivityCount ?? 0;
        return count == 1 ? "1 activity" : $"{count} activities";
    }
}
