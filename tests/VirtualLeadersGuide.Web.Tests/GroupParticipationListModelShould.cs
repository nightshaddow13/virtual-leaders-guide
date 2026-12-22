using VirtualLeadersGuide.Web.Groups;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="GroupParticipationListModel"/> (P7-10, #154; wireframe 7d's Groups panel).</remarks>
public class GroupParticipationListModelShould
{
    private static readonly Guid RoundRobinId = Guid.NewGuid();

    private static GroupDto Group(string name, int sortOrder) =>
        new() { Id = Guid.NewGuid(), EventId = Guid.NewGuid(), Name = name, SortOrder = sortOrder };

    private static RoundRobinGroupDto Taking(GroupDto group, int sortOrder, Guid? roundRobinId = null) =>
        new() { Id = Guid.NewGuid(), RoundRobinId = roundRobinId ?? RoundRobinId, GroupId = group.Id, SortOrder = sortOrder };

    [Fact]
    public void ListTheParticipatingGroupsInTheOrderTheyWereAddedWithPositions()
    {
        GroupDto den1 = Group("Den 1", 0), den2 = Group("Den 2", 1), den3 = Group("Den 3", 2);

        var model = new GroupParticipationListModel([den1, den2, den3], RoundRobinId, [Taking(den3, 0), Taking(den1, 1)]);

        Assert.Equal([("Den 3", 1), ("Den 1", 2)], model.Rows.Select(row => (row.GroupName, row.Position)));
    }

    [Fact]
    public void OfferOnlyTheGroupsNotTakingPart_InTheGroupsOwnOrder()
    {
        GroupDto den1 = Group("Den 1", 0), den2 = Group("Den 2", 1), den3 = Group("Den 3", 2);

        var model = new GroupParticipationListModel([den3, den1, den2], RoundRobinId, [Taking(den2, 0)]);

        Assert.Equal(["Den 1", "Den 3"], model.Addable.Select(group => group.Name));
    }

    [Fact]
    public void ReadNofMGroups_ForTheSummary()
    {
        GroupDto den1 = Group("Den 1", 0), den2 = Group("Den 2", 1);

        var model = new GroupParticipationListModel([den1, den2], RoundRobinId, [Taking(den1, 0)]);

        Assert.Equal("1 of 2 Groups", model.Summary);
    }

    [Fact]
    public void IgnoreAnotherRoundRobinsRows()
    {
        GroupDto den1 = Group("Den 1", 0);

        var model = new GroupParticipationListModel([den1], RoundRobinId, [Taking(den1, 0, roundRobinId: Guid.NewGuid())]);

        Assert.Empty(model.Rows);
        Assert.Equal(["Den 1"], model.Addable.Select(group => group.Name));
    }

    [Fact]
    public void DropARowWhoseGroupIsMissing()
    {
        GroupDto den1 = Group("Den 1", 0);
        GroupDto deleted = Group("Den 2", 1);

        var model = new GroupParticipationListModel([den1], RoundRobinId, [Taking(den1, 0), Taking(deleted, 1)]);

        Assert.Equal(["Den 1"], model.Rows.Select(row => row.GroupName));
        Assert.Equal("1 of 1 Groups", model.Summary);
    }

    [Fact]
    public void ReportHasNoGroups_WhenTheEventHasNone()
    {
        var model = new GroupParticipationListModel([], RoundRobinId, []);

        Assert.True(model.HasNoGroups);
        Assert.False(model.AllAdded);
    }

    [Fact]
    public void ReportAllAdded_WhenEveryGroupTakesPart()
    {
        GroupDto den1 = Group("Den 1", 0);

        var model = new GroupParticipationListModel([den1], RoundRobinId, [Taking(den1, 0)]);

        Assert.True(model.AllAdded);
        Assert.False(model.HasNoGroups);
        Assert.Empty(model.Addable);
    }
}
