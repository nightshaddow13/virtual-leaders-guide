namespace VirtualLeadersGuide.Web.Activities;

/// <summary>Which Tier a <see cref="TierNode"/> is.</summary>
public enum TierKind
{
    Tab,
    SubTab,
    Section,
    SubSection
}

/// <summary>One Activity sitting under a Tier in the live tree (wireframe turn 2a).</summary>
/// <param name="ActivityId">The placed Activity.</param>
/// <param name="ActivityName">Its display name.</param>
/// <param name="IsThisActivity">Whether this is the Activity whose page is open - drawn lit.</param>
/// <param name="PlacementId">The saved Placement's id, or <see langword="null"/> for an unsaved ghost row (P5-12, #97).</param>
/// <param name="Path">The Tier path this row sits at - what a remove names in its dialog, toast, and Undo.</param>
/// <param name="SortOrder">What the row is ordered by: the stored value, which may have gaps; <see cref="int.MaxValue"/> for a row saved since the tree was last read, whose value isn't known; 0 for a ghost. Display position is <see cref="Position"/>.</param>
public sealed record PlacementLeaf(
    Guid ActivityId, string ActivityName, bool IsThisActivity,
    Guid? PlacementId, PlacementPath Path, int SortOrder)
{
    /// <summary>Whether this is an unsaved ghost row - drawn dashed. Derived from <see cref="PlacementId"/>, so a row can't claim to be both saved and pending.</summary>
    public bool IsPending => PlacementId is null;

    /// <summary>Zero-based index among the saved rows sharing this path - what a move or Undo sends to Api (ADR-0079); 0 for a ghost.</summary>
    public int Position { get; init; }

    /// <summary>How many saved rows share this path; 0 for a ghost, which never counts as a neighbour.</summary>
    public int SavedCount { get; init; }

    /// <summary>Whether there is a saved row above this one to move past.</summary>
    public bool CanMoveUp => !IsPending && Position > 0;

    /// <summary>Whether there is a saved row below this one to move past.</summary>
    public bool CanMoveDown => !IsPending && Position < SavedCount - 1;

    /// <summary>Always empty - a placed Activity is a leaf. Exists so <c>RadzenTree</c>'s single level can read the same <c>Items</c> property off every row, tier or leaf.</summary>
    public IEnumerable<object> Items => [];
}

/// <summary>Which way a row moves within its path; the value is the step added to its position.</summary>
public enum PlacementDirection
{
    /// <summary>One place earlier.</summary>
    Up = -1,

    /// <summary>One place later.</summary>
    Down = 1
}

/// <summary>A request to move one saved row a step within its path (P5-13, #98).</summary>
/// <param name="Leaf">The row to move.</param>
/// <param name="Direction">Which way.</param>
public sealed record PlacementMove(PlacementLeaf Leaf, PlacementDirection Direction);

/// <summary>Which arrow should take focus once a move has been redrawn, so keyboard users keep their place (P5-13, #98).</summary>
/// <param name="PlacementId">The moved row.</param>
/// <param name="Direction">The direction that was used.</param>
public sealed record PlacementFocusRequest(Guid PlacementId, PlacementDirection Direction);

/// <summary>One Tier row in the live tree, with whatever hangs beneath it.</summary>
public sealed class TierNode
{
    internal TierNode(TierKind kind, string name, int sortOrder, bool isPending)
    {
        Kind = kind;
        Name = name;
        SortOrder = sortOrder;
        IsPending = isPending;
    }

    /// <summary>Which Tier this is.</summary>
    public TierKind Kind { get; }

    /// <summary>This Tier's display name.</summary>
    public string Name { get; }

    /// <summary>Its position among siblings - server Tiers keep theirs, Tiers only a ghost would create sort last.</summary>
    public int SortOrder { get; }

    /// <summary>Whether this Tier exists only because of an unsaved ghost row - drawn with a NEW badge (wireframe 2b).</summary>
    public bool IsPending { get; }

    /// <summary>Child Tiers, ordered Sub Tabs, Sections, Sub Sections, then by <see cref="SortOrder"/> and name.</summary>
    public IReadOnlyList<TierNode> Children => ChildList;

    /// <summary>Activities placed directly at this Tier, saved rows in <c>SortOrder</c> (then name) followed by ghosts.</summary>
    public IReadOnlyList<PlacementLeaf> Leaves => LeafList;

    /// <summary>Everything that hangs beneath this Tier - its placed Activities, then its child Tiers - as one list, the shape <c>RadzenTree</c>'s level template walks.</summary>
    public IEnumerable<object> Items => LeafList.Cast<object>().Concat(ChildList);

    internal List<TierNode> ChildList { get; } = [];

    internal List<PlacementLeaf> LeafList { get; } = [];
}

/// <summary>One autofill choice at a level, with how many Activities are placed at or under it ("6 activities", wireframe 1e-2).</summary>
/// <param name="Name">The Tier's name.</param>
/// <param name="ActivityCount">Distinct Activities placed at or under it, ghosts included.</param>
public sealed record TierOption(string Name, int ActivityCount);

/// <summary>One Tier named by kind and name - a level a removal reaps or leaves standing.</summary>
/// <param name="Kind">Which Tier this is.</param>
/// <param name="Name">Its name.</param>
public sealed record TierRef(TierKind Kind, string Name);

/// <summary>What removing one saved Placement does to the guide (P5-12, #97; wireframe turn 2c).</summary>
/// <param name="Path">The removed Placement's Tier path.</param>
/// <param name="Reaped">Tiers nothing else references afterwards, deepest first - Api deletes them with the Placement.</param>
/// <param name="Surviving">Tiers on the path that stay because something else still uses them, shallowest first.</param>
/// <param name="OtherPlacementsOfThisActivity">How many saved Placements the Activity keeps. Zero means this is its last (ADR-0050).</param>
/// <param name="SurvivorHeldByInfoPageOnly">Whether some surviving Tier is kept alive by no other Activity Placement, only by an InfoPage's (P5-24, #208).</param>
public sealed record RemovalImpact(
    PlacementPath Path, IReadOnlyList<TierRef> Reaped, IReadOnlyList<TierRef> Surviving, int OtherPlacementsOfThisActivity,
    bool SurvivorHeldByInfoPageOnly = false);

/// <summary>What deleting a whole Activity does to the guide (P5-9, #95).</summary>
/// <param name="PlacementCount">How many saved Placements go with the Activity.</param>
/// <param name="Reaped">Tiers nothing else references afterwards, deepest level first - Api deletes them with the Activity.</param>
public sealed record ActivityDeletionImpact(int PlacementCount, IReadOnlyList<TierRef> Reaped);

/// <summary>What deleting an InfoPage does to the guide (P5-25, #209).</summary>
/// <param name="Path">Where the InfoPage is placed, or <see langword="null"/> if it isn't.</param>
/// <param name="Reaped">Tiers nothing else references afterwards, deepest first - Api deletes them with the InfoPage.</param>
public sealed record InfoPageDeletionImpact(PlacementPath? Path, IReadOnlyList<TierRef> Reaped);

/// <summary>One level of a resolved path, for the NEW badges (wireframe 1e-7).</summary>
/// <param name="Kind">Which Tier this level is.</param>
/// <param name="Name">The name as it will be sent (canonicalized to an existing Tier's casing when one matches).</param>
/// <param name="IsNew">Whether saving would create this Tier - false when it exists on the server or an earlier ghost row already introduces it.</param>
public sealed record PathLevel(TierKind Kind, string Name, bool IsNew);

/// <summary>
/// The Activity page's working model of an Event's Tier tree: what the server holds, merged with this
/// session's unsaved ghost rows (P5-11, #96; plan decision 4). Drives the live tree, every autofill level's
/// choices, canonical casing, the "did you mean" nudge, and duplicate detection - all client-side, so a
/// second "Place it" can reuse a Tier an earlier ghost introduced, and an exact repeat is caught before
/// Save rather than as a 409 from it.
/// </summary>
/// <remarks>
/// Built purely from Placement paths: a Tier only exists while something is placed under it (ADR-0046), so
/// the tree is the union of every Placement's path. Matching is by name, case-insensitively, scoped by the
/// parent chain - the same rules <c>ActivityPlacementResourceDefinition</c> applies server-side, so the two
/// can't disagree about whether a typed name is an existing Tier.
/// <para>
/// Api's <c>PublicGuideAssembler</c> orders the public guide by the same rules as this tree: change one, change
/// the other, and keep their paired test cases (<c>PlacementTreeModelShould</c> /
/// <c>PublicGuideEndpointsShould</c>) in step.
/// </para>
/// </remarks>
public sealed class PlacementTreeModel
{
    private const int PendingSortOrder = int.MaxValue;

    private readonly List<TierNode> _roots = [];
    private readonly HashSet<PlacementPath> _thisActivitysPaths = [];
    private readonly PlacementTreeDto _server;

    /// <summary>Builds the merged model.</summary>
    /// <param name="server">The Event's persisted Tiers and Placements.</param>
    /// <param name="activityId">The Activity whose page is open.</param>
    /// <param name="activityName">That Activity's name, shown on its ghost rows.</param>
    /// <param name="activityNames">Every Activity on the Event by id, for the other rows in the tree.</param>
    /// <param name="ghosts">This session's not-yet-saved Placements for <paramref name="activityId"/>, oldest first.</param>
    /// <param name="savedSinceLoad">Placements of this Activity written after <paramref name="server"/> was read - drawn as saved rows, since the page can't always read it again.</param>
    public PlacementTreeModel(
        PlacementTreeDto server, Guid activityId, string activityName,
        IReadOnlyDictionary<Guid, string> activityNames, IReadOnlyList<PlacementPath> ghosts,
        IReadOnlyList<(Guid Id, PlacementPath Path)>? savedSinceLoad = null)
    {
        _server = server;
        var tabs = server.Tabs.ToDictionary(t => t.Id);
        var subTabs = server.SubTabs.ToDictionary(t => t.Id);
        var sections = server.Sections.ToDictionary(t => t.Id);
        var subSections = server.SubSections.ToDictionary(t => t.Id);

        foreach (PlacementDto placement in server.Placements)
        {
            if (!tabs.TryGetValue(placement.TabId, out TabDto? tab))
            {
                continue;
            }

            SubTabDto? subTab = placement.SubTabId is { } subTabId ? subTabs.GetValueOrDefault(subTabId) : null;
            SectionDto? section = placement.SectionId is { } sectionId ? sections.GetValueOrDefault(sectionId) : null;
            SubSectionDto? subSection = placement.SubSectionId is { } subSectionId ? subSections.GetValueOrDefault(subSectionId) : null;

            var path = new PlacementPath(tab.Name, subTab?.Name, section?.Name, subSection?.Name);
            TierNode deepest = Insert(path, pending: false,
                tab.SortOrder, subTab?.SortOrder ?? 0, section?.SortOrder ?? 0, subSection?.SortOrder ?? 0);

            bool isThis = placement.ActivityId == activityId;
            deepest.LeafList.Add(new PlacementLeaf(
                placement.ActivityId, isThis ? activityName : activityNames.GetValueOrDefault(placement.ActivityId, "(unknown activity)"),
                isThis, placement.Id, path, placement.SortOrder));

            if (isThis)
            {
                _thisActivitysPaths.Add(path);
            }
        }

        foreach ((Guid id, PlacementPath saved) in savedSinceLoad ?? [])
        {
            PlacementPath path = Canonicalize(saved);
            TierNode deepest = Insert(path, pending: false, PendingSortOrder, PendingSortOrder, PendingSortOrder, PendingSortOrder);
            deepest.LeafList.Add(new PlacementLeaf(
                activityId, activityName, IsThisActivity: true, id, path, SortOrder: PendingSortOrder));
            _thisActivitysPaths.Add(path);
        }

        foreach (PlacementPath ghost in ghosts)
        {
            PlacementPath path = Canonicalize(ghost);
            TierNode deepest = Insert(path, pending: true, PendingSortOrder, PendingSortOrder, PendingSortOrder, PendingSortOrder);
            deepest.LeafList.Add(new PlacementLeaf(
                activityId, activityName, IsThisActivity: true, PlacementId: null, path, SortOrder: 0));
            _thisActivitysPaths.Add(path);
        }

        SortRecursively(_roots);
    }

    /// <summary>The tree's top level - every Tab - ordered by <see cref="TierNode.SortOrder"/> then name.</summary>
    public IReadOnlyList<TierNode> Roots => _roots;

    /// <summary>The saved row for <paramref name="placementId"/>, or <see langword="null"/> if it isn't in the tree.</summary>
    /// <param name="placementId">A saved Placement's id.</param>
    public PlacementLeaf? FindLeaf(Guid placementId)
    {
        var pending = new Stack<TierNode>(_roots);
        while (pending.TryPop(out TierNode? node))
        {
            if (node.LeafList.Find(leaf => leaf.PlacementId == placementId) is { } found)
            {
                return found;
            }

            node.ChildList.ForEach(pending.Push);
        }

        return null;
    }

    /// <summary>Every Tab as an autofill choice.</summary>
    public IReadOnlyList<TierOption> TabOptions() => ToOptions(_roots);

    /// <summary>The Sub Tabs under <paramref name="tab"/>, or none if that Tab doesn't exist yet.</summary>
    public IReadOnlyList<TierOption> SubTabOptions(string tab) =>
        ToOptions(FindTab(tab)?.ChildList.Where(c => c.Kind == TierKind.SubTab));

    /// <summary>
    /// The Sections under the chosen parent: <paramref name="subTab"/> when one is set, otherwise the bare
    /// <paramref name="tab"/> - each level only ever lists children of the level above (wireframe 2b).
    /// </summary>
    public IReadOnlyList<TierOption> SectionOptions(string tab, string? subTab) =>
        ToOptions(FindSectionParent(tab, subTab)?.ChildList.Where(c => c.Kind == TierKind.Section));

    /// <summary>The Sub Sections under the Section at the given path.</summary>
    public IReadOnlyList<TierOption> SubSectionOptions(string tab, string? subTab, string section) =>
        ToOptions(FindSectionParent(tab, subTab)?.ChildList
            .FirstOrDefault(c => c.Kind == TierKind.Section && PlacementPath.SameName(c.Name, section))
            ?.ChildList.Where(c => c.Kind == TierKind.SubSection));

    /// <summary>
    /// Rewrites each segment of <paramref name="path"/> to an existing Tier's casing where one matches at
    /// that point in the chain - what Api would resolve it to anyway. Segments past the first that doesn't
    /// match keep their typed casing.
    /// </summary>
    public PlacementPath Canonicalize(PlacementPath path)
    {
        TierNode? tab = FindTab(path.Tab);
        TierNode? subTab = path.SubTab is null ? null : Find(tab, TierKind.SubTab, path.SubTab);
        TierNode? sectionParent = path.SubTab is null ? tab : subTab;
        TierNode? section = path.Section is null ? null : Find(sectionParent, TierKind.Section, path.Section);
        TierNode? subSection = path.SubSection is null ? null : Find(section, TierKind.SubSection, path.SubSection);

        return new PlacementPath(
            tab?.Name ?? path.Tab, subTab?.Name ?? path.SubTab, section?.Name ?? path.Section, subSection?.Name ?? path.SubSection);
    }

    /// <summary>Whether this Activity is already placed at exactly <paramref name="path"/> - on the server or as a ghost (ADR-0046's rule, applied live; wireframe 1e-8).</summary>
    public bool IsAlreadyPlaced(PlacementPath path) => _thisActivitysPaths.Contains(path);

    /// <summary>
    /// What removing the saved Placement <paramref name="placementId"/> would do: which Tiers it empties
    /// (ADR-0046), which ancestors survive, and how many Placements its Activity keeps (P5-12, #97).
    /// </summary>
    /// <param name="placementId">A saved Placement on the Event.</param>
    /// <returns>The impact, or <see langword="null"/> if no such Placement is in the loaded tree.</returns>
    /// <remarks>
    /// Computed over the server's Placements only - ghosts aren't saved, so they neither keep a Tier alive
    /// nor count toward the Activity's remaining total. Which Tiers are reaped comes from
    /// <see cref="ReapedTierIds"/>, shared with <see cref="DescribeDeletion"/>. The removed Placement's path is
    /// walked shallowest-first into a chain; a Sub Tab or Section it doesn't set is simply absent, so the
    /// independent chains need no special-casing. Each link is then reported as reaped or surviving.
    /// </remarks>
    public RemovalImpact? DescribeRemoval(Guid placementId)
    {
        PlacementDto? removed = _server.Placements.FirstOrDefault(p => p.Id == placementId);
        TabDto? tab = removed is null ? null : _server.Tabs.FirstOrDefault(t => t.Id == removed.TabId);
        if (removed is null || tab is null)
        {
            return null;
        }

        HashSet<Guid> reapedIds = ReapedTierIds(_server, [removed]);
        int otherPlacements = _server.Placements.Count(p => p.Id != placementId && p.ActivityId == removed.ActivityId);

        var chain = new List<PathLink> { new(new TierRef(TierKind.Tab, tab.Name), tab.Id) };
        if (removed.SubTabId is { } subTabId && _server.SubTabs.FirstOrDefault(s => s.Id == subTabId) is { } subTab)
        {
            chain.Add(new PathLink(new TierRef(TierKind.SubTab, subTab.Name), subTab.Id));
        }

        if (removed.SectionId is { } sectionId && _server.Sections.FirstOrDefault(s => s.Id == sectionId) is { } section)
        {
            chain.Add(new PathLink(new TierRef(TierKind.Section, section.Name), section.Id));
        }

        if (removed.SubSectionId is { } subSectionId && _server.SubSections.FirstOrDefault(s => s.Id == subSectionId) is { } subSection)
        {
            chain.Add(new PathLink(new TierRef(TierKind.SubSection, subSection.Name), subSection.Id));
        }

        var reaped = new List<TierRef>();
        var surviving = new List<TierRef>();
        bool heldByInfoPageOnly = false;
        for (int level = chain.Count - 1; level >= 0; level--)
        {
            (TierRef tier, Guid id) = chain[level];
            if (reapedIds.Contains(id))
            {
                reaped.Add(tier);
            }
            else
            {
                surviving.Insert(0, tier);
                heldByInfoPageOnly |= !_server.Placements.Any(p => p.Id != placementId
                    && (p.TabId == id || p.SubTabId == id || p.SectionId == id || p.SubSectionId == id));
            }
        }

        string? NameAt(TierKind kind) => chain.Where(link => link.Tier.Kind == kind).Select(link => link.Tier.Name).FirstOrDefault();
        var path = new PlacementPath(tab.Name, NameAt(TierKind.SubTab), NameAt(TierKind.Section), NameAt(TierKind.SubSection));
        return new RemovalImpact(path, reaped, surviving, otherPlacements, heldByInfoPageOnly);
    }

    /// <summary>
    /// What deleting the whole Activity <paramref name="activityId"/> would do: how many saved Placements go
    /// with it and which Tiers they leave empty (ADR-0046, P5-9 #95).
    /// </summary>
    /// <param name="activityId">An Activity on the Event.</param>
    /// <returns>The impact - a zero count and nothing reaped when the Activity has no saved Placement.</returns>
    /// <remarks>
    /// The same prediction as <see cref="DescribeRemoval"/>, applied to every one of the Activity's saved
    /// Placements at once, mirroring Api's <c>TierReaper</c> taking a collection. Reaped Tiers come back
    /// deepest level first, then by name.
    /// </remarks>
    public ActivityDeletionImpact DescribeDeletion(Guid activityId) => DescribeDeletion(_server, activityId);

    /// <summary>
    /// <see cref="DescribeDeletion(Guid)"/> for a caller holding only the Event's persisted tree - the
    /// Activity list, which has no builder or ghost rows to build a model around.
    /// </summary>
    /// <param name="server">The Event's persisted Tiers and Placements.</param>
    /// <param name="activityId">An Activity on the Event.</param>
    /// <returns>The impact - a zero count and nothing reaped when the Activity has no saved Placement.</returns>
    public static ActivityDeletionImpact DescribeDeletion(PlacementTreeDto server, Guid activityId)
    {
        List<PlacementDto> removing = [.. server.Placements.Where(p => p.ActivityId == activityId)];
        HashSet<Guid> reapedIds = ReapedTierIds(server, removing);

        TierRef[] reaped =
        [
            .. TierLevels(server, reapedIds, []).SelectMany(level => level.Tiers
                .Where(tier => reapedIds.Contains(tier.Id))
                .Select(tier => tier.Name)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(name => new TierRef(level.Kind, name)))
        ];

        return new ActivityDeletionImpact(removing.Count, reaped);
    }

    /// <summary>
    /// Which Tiers removing an InfoPage's Placement would empty (ADR-0046, P5-24 #208) - the same rules as
    /// <see cref="DescribeRemoval"/>.
    /// </summary>
    /// <param name="server">The Event's persisted Tiers and Placements.</param>
    /// <param name="infoPagePlacementId">A saved InfoPage Placement on the Event.</param>
    /// <returns>The reaped Tiers, deepest first - empty if none, or if no such Placement is in the tree.</returns>
    /// <remarks>The removed row is reshaped as a Placement so the one reap walk decides it too; its id excludes it from the references.</remarks>
    public static IReadOnlyList<TierRef> DescribeInfoPagePlacementRemoval(PlacementTreeDto server, Guid infoPagePlacementId)
    {
        if (server.InfoPagePlacements.FirstOrDefault(p => p.Id == infoPagePlacementId) is not { } removed)
        {
            return [];
        }

        var path = new PlacementDto
        {
            Id = removed.Id, ActivityId = Guid.Empty, TabId = removed.TabId, SubTabId = removed.SubTabId, SortOrder = 0
        };
        HashSet<Guid> reapedIds = ReapedTierIds(server, [path]);

        return
        [
            .. TierLevels(server, reapedIds, []).SelectMany(level => level.Tiers
                .Where(tier => reapedIds.Contains(tier.Id))
                .Select(tier => new TierRef(level.Kind, tier.Name)))
        ];
    }

    /// <summary>What deleting the InfoPage <paramref name="infoPageId"/> would do to its Placement and Tiers (P5-25, #209).</summary>
    /// <param name="server">The Event's persisted Tiers and Placements.</param>
    /// <param name="infoPageId">An InfoPage on the Event.</param>
    /// <returns>The impact - no path and nothing reaped when the InfoPage isn't placed.</returns>
    public static InfoPageDeletionImpact DescribeInfoPageDeletion(PlacementTreeDto server, Guid infoPageId)
    {
        if (server.InfoPagePlacements.FirstOrDefault(p => p.InfoPageId == infoPageId) is not { } placement)
        {
            return new InfoPageDeletionImpact(null, []);
        }

        return new InfoPageDeletionImpact(
            server.PathsByInfoPage().GetValueOrDefault(infoPageId),
            DescribeInfoPagePlacementRemoval(server, placement.Id));
    }

    /// <summary>One level of the removed Placement's path: the Tier and its server id, for matching against other Placements and child Tiers.</summary>
    private readonly record struct PathLink(TierRef Tier, Guid Id);

    /// <summary>One Tier level, described once so the reap decision and the deletion summary walk the same table.</summary>
    /// <param name="Kind">Which level this is.</param>
    /// <param name="IdOf">The Tier of this level a Placement sits at, or <see langword="null"/> if its path skips the level.</param>
    /// <param name="HasLiveChild">Whether a child Tier of this level, not itself being reaped, still hangs under the given Tier.</param>
    /// <param name="Tiers">Every persisted Tier of this level, by id and name.</param>
    private readonly record struct TierLevel(
        TierKind Kind, Func<PlacementDto, Guid?> IdOf, Func<Guid, bool> HasLiveChild, IEnumerable<(Guid Id, string Name)> Tiers);

    /// <summary>The four Tier levels, deepest first - the order a reap has to decide them in, children before parents.</summary>
    /// <param name="server">The Event's persisted Tiers and Placements.</param>
    /// <param name="reaped">The Tiers already decided to be reaped; a child in this set no longer keeps its parent alive. Read lazily, so it can still be growing as the levels are walked.</param>
    /// <param name="removingIds">Placements being removed, so an InfoPage Placement among them keeps nothing alive.</param>
    private static TierLevel[] TierLevels(PlacementTreeDto server, HashSet<Guid> reaped, HashSet<Guid> removingIds) =>
    [
        new(TierKind.SubSection, p => p.SubSectionId, _ => false,
            server.SubSections.Select(t => (t.Id, t.Name))),
        new(TierKind.Section, p => p.SectionId,
            id => server.SubSections.Any(s => s.SectionId == id && !reaped.Contains(s.Id)),
            server.Sections.Select(t => (t.Id, t.Name))),
        new(TierKind.SubTab, p => p.SubTabId,
            id => server.Sections.Any(s => s.ParentSubTabId == id && !reaped.Contains(s.Id))
                || server.InfoPagePlacements.Any(p => p.SubTabId == id && !removingIds.Contains(p.Id))
                || server.RoundRobins.Any(r => r.SubTabId == id),
            server.SubTabs.Select(t => (t.Id, t.Name))),
        new(TierKind.Tab, p => p.TabId,
            id => server.SubTabs.Any(s => s.TabId == id && !reaped.Contains(s.Id))
                || server.Sections.Any(s => s.ParentTabId == id && !reaped.Contains(s.Id))
                || server.InfoPagePlacements.Any(p => p.TabId == id && !removingIds.Contains(p.Id))
                || server.RoundRobins.Any(r => r.TabId == id && r.SubTabId is null),
            server.Tabs.Select(t => (t.Id, t.Name)))
    ];

    /// <summary>
    /// The ids of every Tier left unreferenced once <paramref name="removing"/> is gone - the same rules as
    /// Api's <c>TierReaper</c>, decided bottom-up so a Tier whose only remaining children are themselves
    /// reaped is reaped too. A Tier survives while any other Placement (Activity or InfoPage) names it, a Round Robin owns exactly that screen (ADR-0083), or any child Tier that isn't
    /// itself reaped hangs under it. The Web and Api copies can't share code across the project boundary:
    /// change one, change the other, and keep their paired test cases (<c>PlacementTreeModelShould</c> /
    /// <c>PlacementsResourceShould</c> / <c>ActivitiesResourceShould</c> /
    /// <c>InfoPagePlacementsResourceShould</c>) in step.
    /// </summary>
    private static HashSet<Guid> ReapedTierIds(PlacementTreeDto server, IReadOnlyCollection<PlacementDto> removing)
    {
        HashSet<Guid> removingIds = [.. removing.Select(p => p.Id)];
        List<PlacementDto> others = [.. server.Placements.Where(p => !removingIds.Contains(p.Id))];
        var reaped = new HashSet<Guid>();

        foreach (TierLevel level in TierLevels(server, reaped, removingIds))
        {
            foreach (Guid id in removing.Select(level.IdOf).OfType<Guid>().Distinct())
            {
                if (!others.Any(p => level.IdOf(p) == id) && !level.HasLiveChild(id))
                {
                    reaped.Add(id);
                }
            }
        }

        return reaped;
    }

    /// <summary>Each level of <paramref name="path"/> with whether saving would create it - for the NEW badges.</summary>
    public IReadOnlyList<PathLevel> Describe(PlacementPath path)
    {
        var levels = new List<PathLevel>();
        TierNode? tab = FindTab(path.Tab);
        levels.Add(new PathLevel(TierKind.Tab, tab?.Name ?? path.Tab, tab is null));

        TierNode? parent = tab;
        TierNode? sectionParent = tab;
        if (path.SubTab is not null)
        {
            TierNode? subTab = Find(parent, TierKind.SubTab, path.SubTab);
            levels.Add(new PathLevel(TierKind.SubTab, subTab?.Name ?? path.SubTab, subTab is null));
            sectionParent = subTab;
        }

        if (path.Section is not null)
        {
            TierNode? section = Find(sectionParent, TierKind.Section, path.Section);
            levels.Add(new PathLevel(TierKind.Section, section?.Name ?? path.Section, section is null));

            if (path.SubSection is not null)
            {
                TierNode? subSection = Find(section, TierKind.SubSection, path.SubSection);
                levels.Add(new PathLevel(TierKind.SubSection, subSection?.Name ?? path.SubSection, subSection is null));
            }
        }

        return levels;
    }

    /// <summary>
    /// The existing option <paramref name="typed"/> matches ignoring case but not exactly - the "did you
    /// mean Waterfront?" nudge (wireframe 1e-8) - or <see langword="null"/> when there's no near-miss.
    /// </summary>
    /// <param name="options">The level's current choices.</param>
    /// <param name="typed">What the user typed.</param>
    public static string? NearDuplicateOf(IReadOnlyList<TierOption> options, string? typed)
    {
        string? trimmed = typed?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        TierOption? match = options.FirstOrDefault(o => PlacementPath.SameName(o.Name, trimmed));
        return match is not null && !string.Equals(match.Name, trimmed, StringComparison.Ordinal) ? match.Name : null;
    }

    private TierNode? FindTab(string name) => Find(null, TierKind.Tab, name);

    private TierNode? FindSectionParent(string tab, string? subTab)
    {
        TierNode? tabNode = FindTab(tab);
        return subTab is null ? tabNode : Find(tabNode, TierKind.SubTab, subTab);
    }

    private TierNode? Find(TierNode? parent, TierKind kind, string name)
    {
        IEnumerable<TierNode> candidates = parent is null ? (kind == TierKind.Tab ? _roots : []) : parent.ChildList;
        return candidates.FirstOrDefault(c => c.Kind == kind && PlacementPath.SameName(c.Name, name));
    }

    private static List<TierOption> ToOptions(IEnumerable<TierNode>? nodes) =>
        nodes is null ? [] : [.. nodes.Select(n => new TierOption(n.Name, CountActivities(n)))];

    private static int CountActivities(TierNode node)
    {
        var ids = new HashSet<Guid>();
        Collect(node, ids);
        return ids.Count;

        static void Collect(TierNode n, HashSet<Guid> into)
        {
            foreach (PlacementLeaf leaf in n.LeafList)
            {
                into.Add(leaf.ActivityId);
            }

            foreach (TierNode child in n.ChildList)
            {
                Collect(child, into);
            }
        }
    }

    private TierNode Insert(PlacementPath path, bool pending, int tabOrder, int subTabOrder, int sectionOrder, int subSectionOrder)
    {
        TierNode tab = GetOrAdd(_roots, TierKind.Tab, path.Tab, tabOrder, pending);
        TierNode deepest = tab;
        TierNode sectionParent = tab;

        if (path.SubTab is not null)
        {
            deepest = sectionParent = GetOrAdd(tab.ChildList, TierKind.SubTab, path.SubTab, subTabOrder, pending);
        }

        if (path.Section is not null)
        {
            deepest = GetOrAdd(sectionParent.ChildList, TierKind.Section, path.Section, sectionOrder, pending);

            if (path.SubSection is not null)
            {
                deepest = GetOrAdd(deepest.ChildList, TierKind.SubSection, path.SubSection, subSectionOrder, pending);
            }
        }

        return deepest;
    }

    private static TierNode GetOrAdd(List<TierNode> siblings, TierKind kind, string name, int sortOrder, bool pending)
    {
        TierNode? existing = siblings.FirstOrDefault(s => s.Kind == kind && PlacementPath.SameName(s.Name, name));
        if (existing is not null)
        {
            return existing;
        }

        var created = new TierNode(kind, name, sortOrder, pending);
        siblings.Add(created);
        return created;
    }

    private static void SortRecursively(List<TierNode> nodes)
    {
        nodes.Sort((a, b) =>
        {
            int byKind = a.Kind.CompareTo(b.Kind);
            if (byKind != 0)
            {
                return byKind;
            }

            int byOrder = a.SortOrder.CompareTo(b.SortOrder);
            return byOrder != 0 ? byOrder : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });

        foreach (TierNode node in nodes)
        {
            SortRecursively(node.ChildList);
            OrderLeaves(node.LeafList);
        }
    }

    /// <summary>
    /// Orders one path's saved rows the way Api renumbers them (ADR-0079), puts ghosts after them, and stamps
    /// each saved row with its position.
    /// </summary>
    /// <remarks><c>OrderBy</c>, not <c>List.Sort</c>: it is stable, which keeps ghosts in placement order.</remarks>
    private static void OrderLeaves(List<PlacementLeaf> leaves)
    {
        List<PlacementLeaf> saved =
        [
            .. leaves.Where(leaf => !leaf.IsPending)
                .OrderBy(leaf => leaf.SortOrder)
                .ThenBy(leaf => leaf.ActivityName, StringComparer.OrdinalIgnoreCase)
        ];
        List<PlacementLeaf> pending = [.. leaves.Where(leaf => leaf.IsPending)];

        leaves.Clear();
        leaves.AddRange(saved.Select((leaf, index) => leaf with { Position = index, SavedCount = saved.Count }));
        leaves.AddRange(pending);
    }
}
