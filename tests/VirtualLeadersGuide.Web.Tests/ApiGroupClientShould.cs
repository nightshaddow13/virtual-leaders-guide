using System.Net;
using System.Text.Json;
using VirtualLeadersGuide.Web.Groups;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Covers <see cref="ApiGroupClient"/>'s request shape and its status-to-outcome mapping (P7-2, #146; renames P7-4, #148).</remarks>
public class ApiGroupClientShould
{
    [Fact]
    public async Task GetTheEventsGroupsInOrderInOnePage_WhenListing_ForListAsync()
    {
        var eventId = Guid.NewGuid();
        HttpMethod? method = null;
        Uri? uri = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            method = request.Method;
            uri = request.RequestUri;
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        });

        await ApiClientTestFactory.CreateGroupClient(handler).ListAsync(eventId, CancellationToken.None);

        Assert.Equal(HttpMethod.Get, method);
        Assert.Equal("/api/groups", uri!.AbsolutePath);
        Assert.Equal($"?filter=equals(eventId,'{eventId}')&sort=sortOrder,name&page[size]=9999", Uri.UnescapeDataString(uri.Query));
    }

    [Fact]
    public async Task ReturnTheGroupsInResponseOrder_WhenApiRespondsWithOk_ForListAsync()
    {
        var eventId = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new
        {
            data = new[]
            {
                new { type = "groups", id = first.ToString(), attributes = new { eventId, name = "Den 2", sortOrder = 0 } },
                new { type = "groups", id = second.ToString(), attributes = new { eventId, name = "Den 1", sortOrder = 1 } }
            }
        });

        (GroupReadOutcome outcome, IReadOnlyList<GroupDto> groups) =
            await ApiClientTestFactory.CreateGroupClient(handler).ListAsync(eventId, CancellationToken.None);

        Assert.Equal(GroupReadOutcome.Success, outcome);
        Assert.Equal([first, second], groups.Select(group => group.Id));
        Assert.Equal(["Den 2", "Den 1"], groups.Select(group => group.Name));
        Assert.Equal([0, 1], groups.Select(group => group.SortOrder));
        Assert.All(groups, group => Assert.Equal(eventId, group.EventId));
    }

    [Fact]
    public async Task ReturnForbiddenAndNoGroups_WhenApiRespondsWithForbidden_ForListAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden);

        (GroupReadOutcome outcome, IReadOnlyList<GroupDto> groups) =
            await ApiClientTestFactory.CreateGroupClient(handler).ListAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(GroupReadOutcome.Forbidden, outcome);
        Assert.Empty(groups);
    }

    [Fact]
    public async Task ThrowGroupDataUnavailableException_WhenApiRespondsWithAnUnexpectedStatus_ForListAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<GroupDataUnavailableException>(
            () => ApiClientTestFactory.CreateGroupClient(handler).ListAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task ThrowGroupDataUnavailableException_WhenApiIsUnreachable_ForListAsync()
    {
        var handler = StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("simulated Api outage"));

        await Assert.ThrowsAsync<GroupDataUnavailableException>(
            () => ApiClientTestFactory.CreateGroupClient(handler).ListAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task PostOnlyTheEventIdAndName_WhenCreating_ForCreateAsync()
    {
        var eventId = Guid.NewGuid();
        HttpMethod? method = null;
        string? path = null;
        string? body = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            method = request.Method;
            path = request.RequestUri!.AbsolutePath;
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        });

        await ApiClientTestFactory.CreateGroupClient(handler).CreateAsync(eventId, "Den 1", CancellationToken.None);

        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("/api/groups", path);
        using JsonDocument document = JsonDocument.Parse(body!);
        JsonElement data = document.RootElement.GetProperty("data");
        Assert.Equal("groups", data.GetProperty("type").GetString());
        JsonElement attributes = data.GetProperty("attributes");
        Assert.Equal(["eventId", "name"], attributes.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(eventId, attributes.GetProperty("eventId").GetGuid());
        Assert.Equal("Den 1", attributes.GetProperty("name").GetString());
    }

    [Fact]
    public async Task ReturnTheCreatedGroup_WhenApiRespondsWithCreated_ForCreateAsync()
    {
        var eventId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.Created, new
        {
            data = new { type = "groups", id = groupId.ToString(), attributes = new { eventId, name = "Den 1", sortOrder = 3 } }
        });

        (GroupWriteOutcome outcome, GroupDto? group, IReadOnlyList<string> pointers) =
            await ApiClientTestFactory.CreateGroupClient(handler).CreateAsync(eventId, "Den 1", CancellationToken.None);

        Assert.Equal(GroupWriteOutcome.Success, outcome);
        Assert.Empty(pointers);
        Assert.Equal(groupId, group?.Id);
        Assert.Equal(eventId, group?.EventId);
        Assert.Equal("Den 1", group?.Name);
        Assert.Equal(3, group?.SortOrder);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, GroupWriteOutcome.Forbidden)]
    [InlineData(HttpStatusCode.Conflict, GroupWriteOutcome.Conflict)]
    public async Task ReturnTheMatchingOutcome_WhenApiRejectsTheCreate_ForCreateAsync(HttpStatusCode status, GroupWriteOutcome expected)
    {
        var handler = StubHttpMessageHandler.RespondingWith(status);

        (GroupWriteOutcome outcome, GroupDto? group, IReadOnlyList<string> pointers) =
            await ApiClientTestFactory.CreateGroupClient(handler).CreateAsync(Guid.NewGuid(), "Den 1", CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Null(group);
        Assert.Empty(pointers);
    }

    [Fact]
    public async Task ReturnTheErrorPointers_WhenApiRejectsTheCreateAsInvalid_ForCreateAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Input validation failed.", source = new { pointer = "/data/attributes/name" } } }
        });

        (GroupWriteOutcome outcome, GroupDto? group, IReadOnlyList<string> pointers) =
            await ApiClientTestFactory.CreateGroupClient(handler).CreateAsync(Guid.NewGuid(), "Den 1", CancellationToken.None);

        Assert.Equal(GroupWriteOutcome.Invalid, outcome);
        Assert.Null(group);
        Assert.Equal(["/data/attributes/name"], pointers);
    }

    [Fact]
    public async Task ReturnNoPointers_WhenTheInvalidBodyIsUnreadable_ForCreateAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.UnprocessableEntity);

        (GroupWriteOutcome outcome, _, IReadOnlyList<string> pointers) =
            await ApiClientTestFactory.CreateGroupClient(handler).CreateAsync(Guid.NewGuid(), "Den 1", CancellationToken.None);

        Assert.Equal(GroupWriteOutcome.Invalid, outcome);
        Assert.Empty(pointers);
    }

    [Fact]
    public async Task ThrowGroupDataUnavailableException_WhenApiRespondsWithAnUnexpectedStatus_ForCreateAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<GroupDataUnavailableException>(
            () => ApiClientTestFactory.CreateGroupClient(handler).CreateAsync(Guid.NewGuid(), "Den 1", CancellationToken.None));
    }

    [Fact]
    public async Task ThrowGroupDataUnavailableException_WhenApiIsUnreachable_ForCreateAsync()
    {
        var handler = StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("simulated Api outage"));

        await Assert.ThrowsAsync<GroupDataUnavailableException>(
            () => ApiClientTestFactory.CreateGroupClient(handler).CreateAsync(Guid.NewGuid(), "Den 1", CancellationToken.None));
    }

    [Fact]
    public async Task PatchOnlyTheIdAndTheTrimmedName_WhenRenaming_ForRenameAsync()
    {
        var groupId = Guid.NewGuid();
        HttpMethod? method = null;
        string? path = null;
        string? body = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            method = request.Method;
            path = request.RequestUri!.AbsolutePath;
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        await ApiClientTestFactory.CreateGroupClient(handler).RenameAsync(groupId, "  Den 5  ", CancellationToken.None);

        Assert.Equal(HttpMethod.Patch, method);
        Assert.Equal($"/api/groups/{groupId}", path);
        using JsonDocument document = JsonDocument.Parse(body!);
        JsonElement data = document.RootElement.GetProperty("data");
        Assert.Equal("groups", data.GetProperty("type").GetString());
        Assert.Equal(groupId.ToString(), data.GetProperty("id").GetString());
        JsonElement attributes = data.GetProperty("attributes");
        Assert.Equal(["name"], attributes.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Den 5", attributes.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, GroupWriteOutcome.Success)]
    [InlineData(HttpStatusCode.OK, GroupWriteOutcome.Success)]
    [InlineData(HttpStatusCode.Forbidden, GroupWriteOutcome.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, GroupWriteOutcome.NotFound)]
    [InlineData(HttpStatusCode.Conflict, GroupWriteOutcome.Conflict)]
    public async Task ReturnTheMatchingOutcome_WhenApiAnswersTheRename_ForRenameAsync(HttpStatusCode status, GroupWriteOutcome expected)
    {
        var handler = StubHttpMessageHandler.RespondingWith(status);

        (GroupWriteOutcome outcome, IReadOnlyList<string> pointers) =
            await ApiClientTestFactory.CreateGroupClient(handler).RenameAsync(Guid.NewGuid(), "Den 5", CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Empty(pointers);
    }

    [Fact]
    public async Task ReturnTheErrorPointers_WhenApiRejectsTheRenameAsInvalid_ForRenameAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Input validation failed.", source = new { pointer = "/data/attributes/name" } } }
        });

        (GroupWriteOutcome outcome, IReadOnlyList<string> pointers) =
            await ApiClientTestFactory.CreateGroupClient(handler).RenameAsync(Guid.NewGuid(), "Den 5", CancellationToken.None);

        Assert.Equal(GroupWriteOutcome.Invalid, outcome);
        Assert.Equal(["/data/attributes/name"], pointers);
    }

    [Fact]
    public async Task ThrowGroupDataUnavailableException_WhenApiRespondsWithAnUnexpectedStatus_ForRenameAsync()
    {
        var handler = StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<GroupDataUnavailableException>(
            () => ApiClientTestFactory.CreateGroupClient(handler).RenameAsync(Guid.NewGuid(), "Den 5", CancellationToken.None));
    }

    [Fact]
    public async Task ThrowGroupDataUnavailableException_WhenApiIsUnreachable_ForRenameAsync()
    {
        var handler = StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("simulated Api outage"));

        await Assert.ThrowsAsync<GroupDataUnavailableException>(
            () => ApiClientTestFactory.CreateGroupClient(handler).RenameAsync(Guid.NewGuid(), "Den 5", CancellationToken.None));
    }
}
