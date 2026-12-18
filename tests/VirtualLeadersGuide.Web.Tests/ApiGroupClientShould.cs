using System.Net;
using System.Text.Json;
using VirtualLeadersGuide.Web.Groups;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Covers <see cref="ApiGroupClient"/>'s request shape and its status-to-outcome mapping (P7-2, #146).</remarks>
public class ApiGroupClientShould
{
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
}
