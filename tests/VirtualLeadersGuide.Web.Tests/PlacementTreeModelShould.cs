using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.InfoPages;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>
/// Pure-logic coverage of <see cref="PlacementTreeModel"/> (P5-11, #96; plan decision 4): the merged
/// server-plus-ghost tree behind the Activity page's live tree, autofill choices, canonical casing, near-
/// duplicate nudge and duplicate detection. No Blazor, no HTTP - the component tests in
/// <see cref="ActivityPlacementBuilderShould"/> only need to prove the UI is wired to these answers. The InfoPage
/// Placement reap cases are paired with Api's <c>InfoPagePlacementsResourceShould</c> (P5-24, #208).
/// </remarks>
public class PlacementTreeModelShould
{
    private static readonly Guid ThisActivity = Guid.NewGuid();
    private static readonly Guid OtherActivity = Guid.NewGuid();

    private readonly Guid _morning = Guid.NewGuid();
    private readonly Guid _afternoon = Guid.NewGuid();
    private readonly Guid _roundRobin = Guid.NewGuid();
    private readonly Guid _waterfront = Guid.NewGuid();
    private readonly Guid _canoeing = Guid.NewGuid();
    private readonly Guid _afternoonWaterfront = Guid.NewGuid();

    /// <summary>Morning (order 0) › Round Robin › Waterfront › Canoeing holds "Other"; Afternoon (order 1) › Waterfront (a Section directly under the bare Tab) holds "This".</summary>
    private PlacementTreeDto ServerTree() => new()
    {
        Tabs = [new TabDto { Id = _afternoon, Name = "Afternoon", SortOrder = 1 }, new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
        SubTabs = [new SubTabDto { Id = _roundRobin, TabId = _morning, Name = "Round Robin", SortOrder = 0 }],
        Sections =
        [
            new SectionDto { Id = _waterfront, ParentSubTabId = _roundRobin, Name = "Waterfront", SortOrder = 0 },
            new SectionDto { Id = _afternoonWaterfront, ParentTabId = _afternoon, Name = "Waterfront", SortOrder = 0 }
        ],
        SubSections = [new SubSectionDto { Id = _canoeing, SectionId = _waterfront, Name = "Canoeing", SortOrder = 0 }],
        Placements =
        [
            new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SubTabId = _roundRobin, SectionId = _waterfront, SubSectionId = _canoeing, SortOrder = 0 },
            new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _afternoon, SectionId = _afternoonWaterfront, SortOrder = 0 }
        ]
    };

    private PlacementTreeModel Model(params PlacementPath[] ghosts) => new(
        ServerTree(), ThisActivity, "Canoe Basics",
        new Dictionary<Guid, string> { [OtherActivity] = "Swamped Canoe Rescue" }, ghosts);

    [Fact]
    public void OrderTabsBySortOrder_WhenTheTreeIsBuilt_ForRoots()
    {
        Assert.Equal(["Morning", "Afternoon"], Model().Roots.Select(r => r.Name));
    }

    [Fact]
    public void PlaceEachActivityAtTheDeepestTierOfItsPath_WhenTheTreeIsBuilt_ForRoots()
    {
        TierNode morning = Model().Roots[0];

        TierNode canoeing = morning.Children.Single().Children.Single().Children.Single();

        Assert.Equal(TierKind.SubSection, canoeing.Kind);
        PlacementLeaf leaf = Assert.Single(canoeing.Leaves);
        Assert.Equal("Swamped Canoe Rescue", leaf.ActivityName);
        Assert.False(leaf.IsThisActivity);
    }

    [Fact]
    public void LightThisActivitysRows_WhenTheTreeIsBuilt_ForRoots()
    {
        TierNode afternoon = Model().Roots[1].Children.Single();

        PlacementLeaf leaf = Assert.Single(afternoon.Leaves);

        Assert.True(leaf.IsThisActivity);
        Assert.False(leaf.IsPending);
        Assert.Equal("Canoe Basics", leaf.ActivityName);
    }

    [Fact]
    public void ListOnlyTheChosenTabsSubTabs_WhenASubTabIsRequested_ForSubTabOptions()
    {
        PlacementTreeModel model = Model();

        Assert.Equal(["Round Robin"], model.SubTabOptions("Morning").Select(o => o.Name));
        Assert.Empty(model.SubTabOptions("Afternoon"));
        Assert.Empty(model.SubTabOptions("Evening"));
    }

    /// <remarks>Each level lists only children of the level above (wireframe 2b): Afternoon's bare-tab Waterfront isn't offered under Morning's Round Robin, and vice versa.</remarks>
    [Fact]
    public void ScopeSectionsToTheirImmediateParent_WhenSectionsAreRequested_ForSectionOptions()
    {
        PlacementTreeModel model = Model();

        Assert.Equal(["Waterfront"], model.SectionOptions("Morning", "Round Robin").Select(o => o.Name));
        Assert.Empty(model.SectionOptions("Morning", null));
        Assert.Equal(["Waterfront"], model.SectionOptions("Afternoon", null).Select(o => o.Name));
    }

    [Fact]
    public void ListSubSectionsOfTheChosenSectionOnly_WhenSubSectionsAreRequested_ForSubSectionOptions()
    {
        PlacementTreeModel model = Model();

        Assert.Equal(["Canoeing"], model.SubSectionOptions("Morning", "Round Robin", "Waterfront").Select(o => o.Name));
        Assert.Empty(model.SubSectionOptions("Afternoon", null, "Waterfront"));
    }

    [Fact]
    public void CountDistinctActivitiesAtOrUnderEachTier_WhenOptionsAreListed_ForTabOptions()
    {
        PlacementTreeModel model = Model();

        Assert.Equal(1, model.TabOptions().Single(o => o.Name == "Morning").ActivityCount);
        Assert.Equal(1, model.TabOptions().Single(o => o.Name == "Afternoon").ActivityCount);
    }

    [Fact]
    public void RewriteEachSegmentToTheExistingCasing_WhenTheTypedNamesMatchCaseInsensitively_ForCanonicalize()
    {
        PlacementTreeModel model = Model();

        PlacementPath canonical = model.Canonicalize(new PlacementPath("morning", "ROUND robin", "waterfront", "CANOEING"));

        Assert.Equal("Morning › Round Robin › Waterfront › Canoeing", canonical.Display);
    }

    [Fact]
    public void KeepTypedCasingFromTheFirstUnmatchedSegmentOn_WhenTheChainDiverges_ForCanonicalize()
    {
        PlacementTreeModel model = Model();

        PlacementPath canonical = model.Canonicalize(new PlacementPath("morning", "new sub tab", "waterfront"));

        Assert.Equal("Morning › new sub tab › waterfront", canonical.Display);
    }

    [Fact]
    public void FlagAnExactRepeatOfTheServersPath_WhenThisActivityIsAlreadyPlacedThere_ForIsAlreadyPlaced()
    {
        PlacementTreeModel model = Model();

        Assert.True(model.IsAlreadyPlaced(new PlacementPath("afternoon", null, "WATERFRONT")));
    }

    [Fact]
    public void NotFlagADifferentPathOrAnotherActivitysPath_WhenCheckingForDuplicates_ForIsAlreadyPlaced()
    {
        PlacementTreeModel model = Model();

        Assert.False(model.IsAlreadyPlaced(new PlacementPath("Afternoon", "Round Robin")));
        Assert.False(model.IsAlreadyPlaced(new PlacementPath("Morning", "Round Robin", "Waterfront", "Canoeing")));
    }

    // --- decision 4: ghost rows count as existing -------------------------------------------------------

    [Fact]
    public void OfferAGhostIntroducedTabAsAnExistingChoice_WhenAPendingRowCreatesIt_ForTabOptions()
    {
        PlacementTreeModel model = Model(new PlacementPath("Evening"));

        TierOption evening = model.TabOptions().Single(o => o.Name == "Evening");

        Assert.Equal(1, evening.ActivityCount);
    }

    [Fact]
    public void ListGhostIntroducedTiersUnderTheirParents_WhenAPendingRowCreatesThem_ForSectionOptions()
    {
        PlacementTreeModel model = Model(new PlacementPath("Evening", "Campfire", "Songs"));

        Assert.Equal(["Campfire"], model.SubTabOptions("Evening").Select(o => o.Name));
        Assert.Equal(["Songs"], model.SectionOptions("Evening", "Campfire").Select(o => o.Name));
    }

    [Fact]
    public void FlagARepeatOfAGhostsPath_WhenThePendingRowAlreadyHoldsIt_ForIsAlreadyPlaced()
    {
        PlacementTreeModel model = Model(new PlacementPath("Evening", "Campfire"));

        Assert.True(model.IsAlreadyPlaced(new PlacementPath("EVENING", "campfire")));
        Assert.False(model.IsAlreadyPlaced(new PlacementPath("Evening")));
    }

    [Fact]
    public void CanonicalizeAgainstAGhostIntroducedTier_WhenALaterRowReusesItWithDifferentCasing_ForCanonicalize()
    {
        PlacementTreeModel model = Model(new PlacementPath("Evening"));

        Assert.Equal("Evening", model.Canonicalize(new PlacementPath("evening")).Tab);
    }

    [Fact]
    public void DrawGhostRowsPendingAndMarkOnlyGhostCreatedTiersPending_WhenGhostsAreAdded_ForRoots()
    {
        PlacementTreeModel model = Model(new PlacementPath("Morning", "Round Robin", "Rapids"), new PlacementPath("Evening"));

        TierNode morning = model.Roots.Single(r => r.Name == "Morning");
        TierNode rapids = morning.Children.Single().Children.Single(c => c.Name == "Rapids");
        TierNode evening = model.Roots.Single(r => r.Name == "Evening");

        Assert.False(morning.IsPending);
        Assert.True(rapids.IsPending);
        Assert.True(evening.IsPending);
        Assert.True(Assert.Single(rapids.Leaves).IsPending);
    }

    [Fact]
    public void SortGhostOnlyTabsAfterServerTabs_WhenGhostsAreAdded_ForRoots()
    {
        PlacementTreeModel model = Model(new PlacementPath("Evening"));

        Assert.Equal(["Morning", "Afternoon", "Evening"], model.Roots.Select(r => r.Name));
    }

    // --- NEW badges --------------------------------------------------------------------------------------

    [Fact]
    public void MarkOnlyTheTiersSavingWouldCreate_WhenThePathExtendsAnExistingOne_ForDescribe()
    {
        PlacementTreeModel model = Model();

        IReadOnlyList<PathLevel> levels = model.Describe(new PlacementPath("morning", "Round Robin", "Rapids"));

        Assert.Equal([("Morning", false), ("Round Robin", false), ("Rapids", true)], levels.Select(l => (l.Name, l.IsNew)));
    }

    [Fact]
    public void NotMarkAGhostIntroducedTierNew_WhenAnEarlierPendingRowAlreadyCreatesIt_ForDescribe()
    {
        PlacementTreeModel model = Model(new PlacementPath("Evening"));

        Assert.All(model.Describe(new PlacementPath("evening")), level => Assert.False(level.IsNew));
    }

    [Fact]
    public void MarkEveryLevelNew_WhenNothingOnThePathExists_ForDescribe()
    {
        PlacementTreeModel model = Model();

        IReadOnlyList<PathLevel> levels = model.Describe(new PlacementPath("Evening", "Campfire", "Songs", "Rounds"));

        Assert.Equal(4, levels.Count);
        Assert.All(levels, level => Assert.True(level.IsNew));
    }

    // --- did you mean ------------------------------------------------------------------------------------

    [Fact]
    public void SuggestTheExistingSpelling_WhenTheTypedNameDiffersOnlyByCase_ForNearDuplicateOf()
    {
        IReadOnlyList<TierOption> options = Model().SectionOptions("Afternoon", null);

        Assert.Equal("Waterfront", PlacementTreeModel.NearDuplicateOf(options, "waterfront"));
    }

    [Fact]
    public void SuggestNothing_WhenTheTypedNameMatchesExactlyIsNewOrIsBlank_ForNearDuplicateOf()
    {
        IReadOnlyList<TierOption> options = Model().SectionOptions("Afternoon", null);

        Assert.Null(PlacementTreeModel.NearDuplicateOf(options, "Waterfront"));
        Assert.Null(PlacementTreeModel.NearDuplicateOf(options, "Boating"));
        Assert.Null(PlacementTreeModel.NearDuplicateOf(options, "  "));
        Assert.Null(PlacementTreeModel.NearDuplicateOf(options, null));
    }

    // --- PlacementPath -----------------------------------------------------------------------------------

    [Fact]
    public void TreatPathsAsEqualIgnoringCaseAndPadding_WhenComparingTwoPaths_ForEquals()
    {
        var left = new PlacementPath(" Morning ", "round robin");
        var right = new PlacementPath("MORNING", "Round Robin");

        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.NotEqual(left, new PlacementPath("Morning"));
    }

    [Fact]
    public void RejectASubSectionWithNoSection_WhenAPathIsBuilt_ForConstructor()
    {
        Assert.Throws<ArgumentException>(() => new PlacementPath("Morning", subSection: "Canoeing"));
    }

    [Fact]
    public void RejectABlankTab_WhenAPathIsBuilt_ForConstructor()
    {
        Assert.Throws<ArgumentException>(() => new PlacementPath("   "));
    }

    [Fact]
    public void JoinSetSegmentsWithAChevron_WhenDisplayed_ForDisplay()
    {
        Assert.Equal("Morning › Waterfront", new PlacementPath("Morning", null, "Waterfront").Display);
    }

    // --- DescribeRemoval (P5-12, #97) -------------------------------------------------------------------

    /// <summary>
    /// Morning › Round Robin › Waterfront › Canoeing holds "This" (the placement under test) and "Other" sits at
    /// Morning › Round Robin; "This" is also placed at the bare Afternoon Tab. Which of those Tiers a removal
    /// reaps depends on what <paramref name="otherAtCanoeing"/>/<paramref name="otherAtWaterfront"/> add.
    /// </summary>
    private (PlacementTreeModel Model, Guid Removed) RemovalTree(bool otherAtCanoeing = false, bool otherAtWaterfront = false)
    {
        Guid removed = Guid.NewGuid();
        var placements = new List<PlacementDto>
        {
            new() { Id = removed, ActivityId = ThisActivity, TabId = _morning, SubTabId = _roundRobin, SectionId = _waterfront, SubSectionId = _canoeing, SortOrder = 2 },
            new() { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _afternoon, SortOrder = 0 },
            new() { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SubTabId = _roundRobin, SortOrder = 0 }
        };
        if (otherAtCanoeing)
        {
            placements.Add(new() { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SubTabId = _roundRobin, SectionId = _waterfront, SubSectionId = _canoeing, SortOrder = 0 });
        }

        if (otherAtWaterfront)
        {
            placements.Add(new() { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SubTabId = _roundRobin, SectionId = _waterfront, SortOrder = 0 });
        }

        PlacementTreeDto server = new()
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }, new TabDto { Id = _afternoon, Name = "Afternoon", SortOrder = 1 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = _morning, Name = "Round Robin", SortOrder = 0 }],
            Sections = [new SectionDto { Id = _waterfront, ParentSubTabId = _roundRobin, Name = "Waterfront", SortOrder = 0 }],
            SubSections = [new SubSectionDto { Id = _canoeing, SectionId = _waterfront, Name = "Canoeing", SortOrder = 0 }],
            Placements = placements
        };

        return (new PlacementTreeModel(server, ThisActivity, "Canoe Basics", new Dictionary<Guid, string> { [OtherActivity] = "Swamped Canoe Rescue" }, []), removed);
    }

    [Fact]
    public void ReapTheSubSectionAndSectionButKeepTheSubTabAndTab_WhenNothingElseIsUnderThem_ForDescribeRemoval()
    {
        (PlacementTreeModel model, Guid removed) = RemovalTree();

        RemovalImpact impact = model.DescribeRemoval(removed)!;

        Assert.Equal([TierKind.SubSection, TierKind.Section], impact.Reaped.Select(t => t.Kind));
        Assert.Equal(["Morning", "Round Robin"], impact.Surviving.Select(t => t.Name));
        Assert.Equal("Morning › Round Robin › Waterfront › Canoeing", impact.Path.Display);
    }

    [Fact]
    public void ReapNothing_WhenAnotherActivityIsAtTheSameSubSection_ForDescribeRemoval()
    {
        (PlacementTreeModel model, Guid removed) = RemovalTree(otherAtCanoeing: true);

        RemovalImpact impact = model.DescribeRemoval(removed)!;

        Assert.Empty(impact.Reaped);
        Assert.Equal(["Morning", "Round Robin", "Waterfront", "Canoeing"], impact.Surviving.Select(t => t.Name));
    }

    [Fact]
    public void ReapOnlyTheSubSection_WhenAnotherActivityIsAtItsSection_ForDescribeRemoval()
    {
        (PlacementTreeModel model, Guid removed) = RemovalTree(otherAtWaterfront: true);

        RemovalImpact impact = model.DescribeRemoval(removed)!;

        Assert.Equal([TierKind.SubSection], impact.Reaped.Select(t => t.Kind));
        Assert.Equal(["Canoeing"], impact.Reaped.Select(t => t.Name));
    }

    [Fact]
    public void CountTheActivitysOtherSavedPlacements_WhenDescribed_ForDescribeRemoval()
    {
        (PlacementTreeModel model, Guid removed) = RemovalTree();

        Assert.Equal(1, model.DescribeRemoval(removed)!.OtherPlacementsOfThisActivity);
    }

    [Fact]
    public void IgnoreGhostRows_WhenCountingOtherPlacementsAndTierUse_ForDescribeRemoval()
    {
        (_, Guid removed) = RemovalTree();
        var withGhost = new PlacementTreeModel(
            new PlacementTreeDto
            {
                Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
                Placements = [new PlacementDto { Id = removed, ActivityId = ThisActivity, TabId = _morning, SortOrder = 0 }]
            },
            ThisActivity, "Canoe Basics", new Dictionary<Guid, string>(), [new PlacementPath("Morning"), new PlacementPath("Evening")]);

        RemovalImpact impact = withGhost.DescribeRemoval(removed)!;

        Assert.Equal(0, impact.OtherPlacementsOfThisActivity);
        Assert.Equal([TierKind.Tab], impact.Reaped.Select(t => t.Kind));
    }

    [Fact]
    public void ReturnNull_WhenThePlacementIsNotInTheLoadedTree_ForDescribeRemoval()
    {
        (PlacementTreeModel model, _) = RemovalTree();

        Assert.Null(model.DescribeRemoval(Guid.NewGuid()));
    }

    [Fact]
    public void CarryThePlacementIdPathAndSortOrderOnSavedLeavesAndNullOnGhosts_WhenTheTreeIsBuilt_ForLeaves()
    {
        (PlacementTreeModel model, Guid removed) = RemovalTree();
        TierNode canoeing = model.Roots[0].Children.Single().Children.Single().Children.Single();

        PlacementLeaf leaf = Assert.Single(canoeing.Leaves);

        Assert.Equal(removed, leaf.PlacementId);
        Assert.Equal(2, leaf.SortOrder);
        Assert.Equal("Morning › Round Robin › Waterfront › Canoeing", leaf.Path.Display);
        Assert.Null(Model(new PlacementPath("Evening")).Roots.Single(r => r.Name == "Evening").Leaves.Single().PlacementId);
    }

    /// <summary>One Morning Tab holding this Activity, "Swim Check" and "archery", each at the given stored order.</summary>
    private PlacementTreeModel Bucket(int thisOrder, int swimOrder, int archeryOrder, out Guid thisPlacement)
    {
        var archery = Guid.NewGuid();
        thisPlacement = Guid.NewGuid();
        return new PlacementTreeModel(
            new PlacementTreeDto
            {
                Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
                Placements =
                [
                    new PlacementDto { Id = thisPlacement, ActivityId = ThisActivity, TabId = _morning, SortOrder = thisOrder },
                    new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SortOrder = swimOrder },
                    new PlacementDto { Id = Guid.NewGuid(), ActivityId = archery, TabId = _morning, SortOrder = archeryOrder }
                ]
            },
            ThisActivity, "Canoe Basics", new Dictionary<Guid, string> { [OtherActivity] = "Swim Check", [archery] = "archery" }, []);
    }

    [Fact]
    public void OrderRowsBySortOrderRatherThanName_WhenTheTreeIsBuilt_ForPlacementTreeModel() =>
        Assert.Equal(
            ["Swim Check", "Canoe Basics", "archery"],
            Bucket(thisOrder: 4, swimOrder: 1, archeryOrder: 9, out _).Roots[0].Leaves.Select(l => l.ActivityName));

    [Fact]
    public void BreakTiesByNameIgnoringCase_WhenSortOrdersMatch_ForPlacementTreeModel() =>
        Assert.Equal(
            ["archery", "Canoe Basics", "Swim Check"],
            Bucket(0, 0, 0, out _).Roots[0].Leaves.Select(l => l.ActivityName));

    [Theory]
    [InlineData(0, 0, false, true)]
    [InlineData(4, 1, true, true)]
    [InlineData(20, 2, true, false)]
    public void PositionTheRowAmongItsNeighbours_WhenTheTreeIsBuilt_ForFindLeaf(int thisOrder, int position, bool up, bool down)
    {
        PlacementTreeModel model = Bucket(thisOrder, swimOrder: 2, archeryOrder: 9, out Guid thisPlacement);

        PlacementLeaf leaf = model.FindLeaf(thisPlacement)!;

        Assert.Equal((position, 3, up, down), (leaf.Position, leaf.SavedCount, leaf.CanMoveUp, leaf.CanMoveDown));
    }

    /// <remarks>Api appends a new Placement to its path, so a row the page couldn't re-read belongs at the end.</remarks>
    [Fact]
    public void PutARowSavedSinceTheLoadLast_WhenItSharesAPath_ForPlacementTreeModel()
    {
        var added = Guid.NewGuid();
        var model = new PlacementTreeModel(
            new PlacementTreeDto
            {
                Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
                Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SortOrder = 5 }]
            },
            ThisActivity, "Canoe Basics", new Dictionary<Guid, string> { [OtherActivity] = "Swim Check" }, [],
            [(added, new PlacementPath("Morning"))]);

        Assert.Equal(["Swim Check", "Canoe Basics"], model.Roots[0].Leaves.Select(l => l.ActivityName));
        Assert.Equal(1, model.FindLeaf(added)!.Position);
    }

    [Fact]
    public void KeepGhostsLastAndNotCountThemAsNeighbours_WhenOneSharesThePath_ForPlacementTreeModel()
    {
        var saved = Guid.NewGuid();
        var model = new PlacementTreeModel(
            new PlacementTreeDto
            {
                Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
                Placements = [new PlacementDto { Id = saved, ActivityId = OtherActivity, TabId = _morning, SortOrder = 5 }]
            },
            ThisActivity, "Canoe Basics", new Dictionary<Guid, string> { [OtherActivity] = "Swim Check" }, [new PlacementPath("Morning")]);

        Assert.Equal(["Swim Check", "Canoe Basics"], model.Roots[0].Leaves.Select(l => l.ActivityName));
        Assert.False(model.FindLeaf(saved)!.CanMoveDown);
        PlacementLeaf ghost = model.Roots[0].Leaves[1];
        Assert.False(ghost.CanMoveUp || ghost.CanMoveDown);
    }

    // Paired with PlacementsResourceShould's *_ForDelete cases: TierReaper (Api) and DescribeRemoval (Web)
    // apply the same reference rules and can't share code, so each scenario below exists in both suites.

    private static PlacementTreeModel ModelOf(PlacementTreeDto server) =>
        new(server, ThisActivity, "Canoe Basics", new Dictionary<Guid, string> { [OtherActivity] = "Swamped Canoe Rescue" }, []);

    [Fact]
    public void ReapEveryLevel_WhenNothingElseUsesAnyOfThem_ForDescribeRemoval()
    {
        Guid removed = Guid.NewGuid();
        PlacementTreeModel model = ModelOf(new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = _morning, Name = "Round Robin", SortOrder = 0 }],
            Sections = [new SectionDto { Id = _waterfront, ParentSubTabId = _roundRobin, Name = "Waterfront", SortOrder = 0 }],
            SubSections = [new SubSectionDto { Id = _canoeing, SectionId = _waterfront, Name = "Canoeing", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = removed, ActivityId = ThisActivity, TabId = _morning, SubTabId = _roundRobin, SectionId = _waterfront, SubSectionId = _canoeing, SortOrder = 0 }]
        });

        RemovalImpact impact = model.DescribeRemoval(removed)!;

        Assert.Equal([TierKind.SubSection, TierKind.Section, TierKind.SubTab, TierKind.Tab], impact.Reaped.Select(t => t.Kind));
        Assert.Empty(impact.Surviving);
    }

    [Fact]
    public void ReapASubTabParentedSectionAndItsSubTabButKeepTheTab_ForDescribeRemoval()
    {
        Guid removed = Guid.NewGuid();
        PlacementTreeModel model = ModelOf(new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = _morning, Name = "Round Robin", SortOrder = 0 }],
            Sections = [new SectionDto { Id = _waterfront, ParentSubTabId = _roundRobin, Name = "Waterfront", SortOrder = 0 }],
            Placements =
            [
                new PlacementDto { Id = removed, ActivityId = ThisActivity, TabId = _morning, SubTabId = _roundRobin, SectionId = _waterfront, SortOrder = 0 },
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SortOrder = 0 }
            ]
        });

        RemovalImpact impact = model.DescribeRemoval(removed)!;

        Assert.Equal([TierKind.Section, TierKind.SubTab], impact.Reaped.Select(t => t.Kind));
        Assert.Equal(["Morning"], impact.Surviving.Select(t => t.Name));
    }

    [Fact]
    public void ReapATabParentedSectionButKeepTheTab_ForDescribeRemoval()
    {
        Guid removed = Guid.NewGuid();
        PlacementTreeModel model = ModelOf(new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
            Sections = [new SectionDto { Id = _waterfront, ParentTabId = _morning, Name = "Waterfront", SortOrder = 0 }],
            Placements =
            [
                new PlacementDto { Id = removed, ActivityId = ThisActivity, TabId = _morning, SectionId = _waterfront, SortOrder = 0 },
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SortOrder = 0 }
            ]
        });

        RemovalImpact impact = model.DescribeRemoval(removed)!;

        Assert.Equal([TierKind.Section], impact.Reaped.Select(t => t.Kind));
        Assert.Equal(["Morning"], impact.Surviving.Select(t => t.Name));
    }

    [Fact]
    public void KeepTheSection_WhenOnlyItsSubSectionStillHasPlacements_ForDescribeRemoval()
    {
        Guid removed = Guid.NewGuid();
        PlacementTreeModel model = ModelOf(new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
            Sections = [new SectionDto { Id = _waterfront, ParentTabId = _morning, Name = "Waterfront", SortOrder = 0 }],
            SubSections = [new SubSectionDto { Id = _canoeing, SectionId = _waterfront, Name = "Canoeing", SortOrder = 0 }],
            Placements =
            [
                new PlacementDto { Id = removed, ActivityId = ThisActivity, TabId = _morning, SectionId = _waterfront, SortOrder = 0 },
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SectionId = _waterfront, SubSectionId = _canoeing, SortOrder = 0 }
            ]
        });

        RemovalImpact impact = model.DescribeRemoval(removed)!;

        Assert.Empty(impact.Reaped);
        Assert.Equal(["Morning", "Waterfront"], impact.Surviving.Select(t => t.Name));
    }

    // --- DescribeDeletion (P5-9, #95) -------------------------------------------------------------------
    // Paired with ActivitiesResourceShould's *_ForDelete cases: the same TierReaper rules, applied to every
    // Placement of the Activity at once.

    [Fact]
    public void CountEveryPlacementAndReapTheTiersOnlyThisActivityUsed_ForDescribeDeletion()
    {
        (PlacementTreeModel model, _) = RemovalTree();

        ActivityDeletionImpact impact = model.DescribeDeletion(ThisActivity);

        Assert.Equal(2, impact.PlacementCount);
        Assert.Equal(["Canoeing", "Waterfront", "Afternoon"], impact.Reaped.Select(t => t.Name));
        Assert.Equal([TierKind.SubSection, TierKind.Section, TierKind.Tab], impact.Reaped.Select(t => t.Kind));
    }

    [Fact]
    public void KeepEveryTierAnotherActivityStillUses_ForDescribeDeletion()
    {
        (PlacementTreeModel model, _) = RemovalTree(otherAtCanoeing: true);

        ActivityDeletionImpact impact = model.DescribeDeletion(ThisActivity);

        Assert.Equal(["Afternoon"], impact.Reaped.Select(t => t.Name));
    }

    [Fact]
    public void ReapEveryLevel_WhenTheActivityIsTheOnlyThingUnderItsTab_ForDescribeDeletion()
    {
        PlacementTreeModel model = ModelOf(new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = _morning, Name = "Round Robin", SortOrder = 0 }],
            Sections = [new SectionDto { Id = _waterfront, ParentSubTabId = _roundRobin, Name = "Waterfront", SortOrder = 0 }],
            SubSections = [new SubSectionDto { Id = _canoeing, SectionId = _waterfront, Name = "Canoeing", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _morning, SubTabId = _roundRobin, SectionId = _waterfront, SubSectionId = _canoeing, SortOrder = 0 }]
        });

        ActivityDeletionImpact impact = model.DescribeDeletion(ThisActivity);

        Assert.Equal(1, impact.PlacementCount);
        Assert.Equal([TierKind.SubSection, TierKind.Section, TierKind.SubTab, TierKind.Tab], impact.Reaped.Select(t => t.Kind));
    }

    /// <remarks>The case a one-at-a-time prediction gets wrong: the Tab survives each single removal but not both together - and the shared Tab survives because another Activity sits under it.</remarks>
    [Fact]
    public void ReapOnlyTheTiersNothingElseUses_WhenTwoPlacementsShareATab_ForDescribeDeletion()
    {
        var soleTab = Guid.NewGuid();
        var sharedSection = Guid.NewGuid();
        var soleSection = Guid.NewGuid();
        PlacementTreeModel model = ModelOf(new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }, new TabDto { Id = soleTab, Name = "Evening", SortOrder = 1 }],
            Sections =
            [
                new SectionDto { Id = sharedSection, ParentTabId = _morning, Name = "Shared", SortOrder = 0 },
                new SectionDto { Id = soleSection, ParentTabId = _morning, Name = "Sole", SortOrder = 1 }
            ],
            Placements =
            [
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = _morning, SectionId = sharedSection, SortOrder = 0 },
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _morning, SectionId = soleSection, SortOrder = 0 },
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = soleTab, SortOrder = 0 }
            ]
        });

        ActivityDeletionImpact impact = model.DescribeDeletion(ThisActivity);

        Assert.Equal(["Sole", "Evening"], impact.Reaped.Select(t => t.Name));
    }

    [Fact]
    public void ReapATabOnlyBothOfTheActivitysPlacementsUse_ForDescribeDeletion()
    {
        PlacementTreeModel model = ModelOf(new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
            Sections =
            [
                new SectionDto { Id = _waterfront, ParentTabId = _morning, Name = "Waterfront", SortOrder = 0 }
            ],
            Placements =
            [
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _morning, SortOrder = 0 },
                new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _morning, SectionId = _waterfront, SortOrder = 0 }
            ]
        });

        ActivityDeletionImpact impact = model.DescribeDeletion(ThisActivity);

        Assert.Equal(2, impact.PlacementCount);
        Assert.Equal([TierKind.Section, TierKind.Tab], impact.Reaped.Select(t => t.Kind));
    }

    /// <remarks>The Activity list has no model to build, only the tree it just read - the static form must agree with the instance one.</remarks>
    [Fact]
    public void AgreeWithTheInstanceForm_WhenGivenOnlyTheTree_ForDescribeDeletion()
    {
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
            Sections = [new SectionDto { Id = _waterfront, ParentTabId = _morning, Name = "Waterfront", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _morning, SectionId = _waterfront, SortOrder = 0 }]
        };

        ActivityDeletionImpact fromTree = PlacementTreeModel.DescribeDeletion(server, ThisActivity);

        Assert.Equal(ModelOf(server).DescribeDeletion(ThisActivity).Reaped, fromTree.Reaped);
        Assert.Equal([TierKind.Section, TierKind.Tab], fromTree.Reaped.Select(t => t.Kind));
    }

    [Fact]
    public void CountNothingAndReapNothing_WhenTheActivityHasNoSavedPlacement_ForDescribeDeletion()
    {
        (PlacementTreeModel model, _) = RemovalTree();

        ActivityDeletionImpact impact = model.DescribeDeletion(Guid.NewGuid());

        Assert.Equal(0, impact.PlacementCount);
        Assert.Empty(impact.Reaped);
    }

    [Fact]
    public void IgnoreGhostRows_WhenCountingPlacementsAndTierUse_ForDescribeDeletion()
    {
        var withGhost = new PlacementTreeModel(
            new PlacementTreeDto
            {
                Tabs = [new TabDto { Id = _morning, Name = "Morning", SortOrder = 0 }],
                Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = _morning, SortOrder = 0 }]
            },
            ThisActivity, "Canoe Basics", new Dictionary<Guid, string>(), [new PlacementPath("Morning"), new PlacementPath("Evening")]);

        ActivityDeletionImpact impact = withGhost.DescribeDeletion(ThisActivity);

        Assert.Equal(1, impact.PlacementCount);
        Assert.Equal([TierKind.Tab], impact.Reaped.Select(t => t.Kind));
    }

    // --- InfoPage Placements -------------------------------------------------------------------------

    [Fact]
    public void KeepTheTab_WhenAnInfoPageFillsIt_ForDescribeDeletion()
    {
        Guid activity = Guid.NewGuid();
        Guid tab = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Logistics", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Arrival", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = activity, TabId = tab, SortOrder = 0 }],
            InfoPagePlacements = [new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = Guid.NewGuid(), TabId = tab, SubTabId = _roundRobin }]
        };

        Assert.Empty(PlacementTreeModel.DescribeDeletion(server, activity).Reaped);
    }

    [Fact]
    public void ReapTheSubTabAndTab_WhenOnlyTheInfoPageUsedThem_ForDescribeInfoPagePlacementRemoval()
    {
        Guid tab = Guid.NewGuid();
        Guid placement = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Logistics", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Arrival", SortOrder = 0 }],
            InfoPagePlacements = [new InfoPagePlacementDto { Id = placement, InfoPageId = Guid.NewGuid(), TabId = tab, SubTabId = _roundRobin }]
        };

        IReadOnlyList<TierRef> reaped = PlacementTreeModel.DescribeInfoPagePlacementRemoval(server, placement);

        Assert.Equal([new TierRef(TierKind.SubTab, "Arrival"), new TierRef(TierKind.Tab, "Logistics")], reaped);
    }

    [Fact]
    public void ReapOnlyTheSubTab_WhenActivitiesStillUseTheTab_ForDescribeInfoPagePlacementRemoval()
    {
        Guid tab = Guid.NewGuid();
        Guid placement = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Logistics", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Arrival", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = Guid.NewGuid(), TabId = tab, SortOrder = 0 }],
            InfoPagePlacements = [new InfoPagePlacementDto { Id = placement, InfoPageId = Guid.NewGuid(), TabId = tab, SubTabId = _roundRobin }]
        };

        IReadOnlyList<TierRef> reaped = PlacementTreeModel.DescribeInfoPagePlacementRemoval(server, placement);

        Assert.Equal([new TierRef(TierKind.SubTab, "Arrival")], reaped);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void SayWhetherOnlyAnInfoPageHoldsASurvivor_WhenAPlacementIsRemoved_ForDescribeRemoval(bool anotherActivityOnTab, bool expected)
    {
        Guid tab = Guid.NewGuid();
        Guid removed = Guid.NewGuid();
        List<PlacementDto> placements = [new() { Id = removed, ActivityId = ThisActivity, TabId = tab, SortOrder = 0 }];
        if (anotherActivityOnTab)
        {
            placements.Add(new PlacementDto { Id = Guid.NewGuid(), ActivityId = OtherActivity, TabId = tab, SortOrder = 1 });
        }

        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Logistics", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Arrival", SortOrder = 0 }],
            Placements = placements,
            InfoPagePlacements = [new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = Guid.NewGuid(), TabId = tab, SubTabId = _roundRobin }]
        };

        RemovalImpact impact = ModelOf(server).DescribeRemoval(removed)!;

        Assert.Equal(expected, impact.SurvivorHeldByInfoPageOnly);
    }

    [Fact]
    public void SkipTheRowWithAMissingTab_WhenMappingPlacedInfoPages_ForPathsByInfoPage()
    {
        Guid tab = Guid.NewGuid();
        Guid bare = Guid.NewGuid(), nested = Guid.NewGuid(), orphan = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Logistics", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Arrival", SortOrder = 0 }],
            InfoPagePlacements =
            [
                new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = bare, TabId = tab },
                new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = nested, TabId = tab, SubTabId = _roundRobin },
                new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = orphan, TabId = Guid.NewGuid() }
            ]
        };

        IReadOnlyDictionary<Guid, PlacementPath> paths = server.PathsByInfoPage();

        Assert.Equal(2, paths.Count);
        Assert.Equal("Logistics", paths[bare].Display);
        Assert.Equal("Logistics › Arrival", paths[nested].Display);
    }

    [Fact]
    public void ReportNoPathAndNothingReaped_WhenTheInfoPageIsNotPlaced_ForDescribeInfoPageDeletion()
    {
        InfoPageDeletionImpact impact = PlacementTreeModel.DescribeInfoPageDeletion(new PlacementTreeDto(), Guid.NewGuid());

        Assert.Null(impact.Path);
        Assert.Empty(impact.Reaped);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReapOnlyWhatNothingElseUses_WhenThePlacedInfoPageIsDeleted_ForDescribeInfoPageDeletion(bool activityOnSubTab)
    {
        Guid tab = Guid.NewGuid();
        Guid infoPage = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Logistics", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Arrival", SortOrder = 0 }],
            Placements = activityOnSubTab
                ? [new PlacementDto { Id = Guid.NewGuid(), ActivityId = ThisActivity, TabId = tab, SubTabId = _roundRobin, SortOrder = 0 }]
                : [],
            InfoPagePlacements = [new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = infoPage, TabId = tab, SubTabId = _roundRobin }]
        };

        InfoPageDeletionImpact impact = PlacementTreeModel.DescribeInfoPageDeletion(server, infoPage);

        Assert.Equal("Logistics › Arrival", impact.Path!.Display);
        Assert.Equal(
            activityOnSubTab ? [] : [new TierRef(TierKind.SubTab, "Arrival"), new TierRef(TierKind.Tab, "Logistics")],
            impact.Reaped);
    }

    // --- Round Robins (ADR-0083) - paired with Api's TierReaper cases in PlacementsResourceShould -------

    private static RoundRobinDto RoundRobinOn(Guid tab, Guid? subTab = null) => new()
    {
        Id = Guid.NewGuid(), TabId = tab, SubTabId = subTab, StartsAt = DateTimeOffset.UnixEpoch,
        SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
    };

    [Fact]
    public void KeepTheSubTabAndItsTab_WhenARoundRobinOwnsTheSubTab_ForDescribeDeletion()
    {
        Guid activity = Guid.NewGuid();
        Guid tab = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Saturday", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Rotation", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = activity, TabId = tab, SubTabId = _roundRobin, SortOrder = 0 }],
            RoundRobins = [RoundRobinOn(tab, _roundRobin)]
        };

        Assert.Empty(PlacementTreeModel.DescribeDeletion(server, activity).Reaped);
    }

    [Fact]
    public void KeepTheBareTabButReapItsSubTab_WhenARoundRobinOwnsOnlyTheBareTab_ForDescribeDeletion()
    {
        Guid activity = Guid.NewGuid();
        Guid tab = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Saturday", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Rotation", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = activity, TabId = tab, SubTabId = _roundRobin, SortOrder = 0 }],
            RoundRobins = [RoundRobinOn(tab)]
        };

        Assert.Equal([new TierRef(TierKind.SubTab, "Rotation")], PlacementTreeModel.DescribeDeletion(server, activity).Reaped);
    }

    [Fact]
    public void ReapTheTabAndSubTab_WhenTheRoundRobinBelongsToADifferentScreen_ForDescribeDeletion()
    {
        Guid activity = Guid.NewGuid();
        Guid tab = Guid.NewGuid();
        Guid otherTab = Guid.NewGuid();
        var server = new PlacementTreeDto
        {
            Tabs = [new TabDto { Id = tab, Name = "Saturday", SortOrder = 0 }, new TabDto { Id = otherTab, Name = "Sunday", SortOrder = 1 }],
            SubTabs = [new SubTabDto { Id = _roundRobin, TabId = tab, Name = "Rotation", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = activity, TabId = tab, SubTabId = _roundRobin, SortOrder = 0 }],
            RoundRobins = [RoundRobinOn(otherTab)]
        };

        Assert.Equal(
            [new TierRef(TierKind.SubTab, "Rotation"), new TierRef(TierKind.Tab, "Saturday")],
            PlacementTreeModel.DescribeDeletion(server, activity).Reaped);
    }
}
