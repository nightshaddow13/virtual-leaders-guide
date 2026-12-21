using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Coverage for <c>/api/groups</c> (P7-2, #146): Admin/assigned-Director scoping (ADR-0082) and what
/// <c>GroupResourceDefinition</c> does on create, and on rename (P7-4, #148). All four verbs' authorization is
/// covered although the UI only POSTs and PATCHes so far, since the resource exposes them the moment it exists.
/// </remarks>
public class GroupsResourceShould : IAsyncLifetime
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    private ApiWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task SucceedWithCreated_WhenAdminCreatesAGroupOnAnyEvent_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, @event.Id, "Den 1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Den 1", (await AttributesOfAsync(response)).GetProperty("name").GetString());
    }

    [Fact]
    public async Task SucceedWithCreated_WhenAnAssignedDirectorCreatesAGroupOnTheirEvent_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(@event.Id);

        HttpResponseMessage response = await PostAsync(client, @event.Id, "Den 1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorCreatesAGroupOnAnotherEvent_ForPost()
    {
        Event assigned = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(assigned.Id);

        HttpResponseMessage response = await PostAsync(client, other.Id, "Den 1");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorPostsANameThatIsTakenOnAnotherEvent_ForPost()
    {
        Event assigned = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        await _factory.CreateGroupAsync(other.Id, "Den 1");
        using HttpClient client = DirectorClient(assigned.Id);

        HttpResponseMessage response = await PostAsync(client, other.Id, "Den 1");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenACallerWithNoRoleClaimsCreatesAGroup_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = _factory.CreateUserClient(roleClaims: []);

        HttpResponseMessage response = await PostAsync(client, @event.Id, "Den 1");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenAdminCreatesAGroupOnAnUnknownEvent_ForPost()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, Guid.NewGuid(), "Den 1");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("/data/attributes/eventId", await ErrorPointerOfAsync(response));
    }

    [Theory]
    [InlineData("Den 1")]
    [InlineData("den 1")]
    [InlineData("DEN 1")]
    [InlineData("  Den 1  ")]
    public async Task RejectWithConflict_WhenTheNameIsAlreadyTakenOnTheEvent_ForPost(string name)
    {
        Event @event = await _factory.CreateEventAsync();
        await _factory.CreateGroupAsync(@event.Id, "Den 1");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, @event.Id, name);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("/data/attributes/name", await ErrorPointerOfAsync(response));
    }

    [Fact]
    public async Task SucceedWithCreated_WhenTheSameNameIsTakenOnlyOnAnotherEvent_ForPost()
    {
        Event first = await _factory.CreateEventAsync();
        Event second = await _factory.CreateEventAsync();
        await _factory.CreateGroupAsync(first.Id, "Den 1");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, second.Id, "Den 1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task PutTheFirstGroupAtZero_WhenTheEventHasNone_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, @event.Id, "Den 1");

        Assert.Equal(0, (await AttributesOfAsync(response)).GetProperty("sortOrder").GetInt32());
    }

    [Fact]
    public async Task PutTheNewGroupLast_WhenTheEventAlreadyHasGroups_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        await _factory.CreateGroupAsync(@event.Id, "Den 1", sortOrder: 0);
        await _factory.CreateGroupAsync(@event.Id, "Den 2", sortOrder: 4);
        await _factory.CreateGroupAsync(other.Id, "Den 1", sortOrder: 9);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, @event.Id, "Den 3");

        Assert.Equal(5, (await AttributesOfAsync(response)).GetProperty("sortOrder").GetInt32());
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenThePostBodySetsSortOrder_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new { type = "groups", attributes = new { eventId = @event.Id, name = "Den 1", sortOrder = 7 } }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/groups", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task TrimTheName_WhenItHasSurroundingWhitespace_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, @event.Id, "  Webelos Patrol  ");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using HttpResponseMessage read = await SendAsync(client, HttpMethod.Get, "/api/groups");
        using JsonDocument document = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.Equal("Webelos Patrol", document.RootElement.GetProperty("data")[0].GetProperty("attributes").GetProperty("name").GetString());
    }

    [Fact]
    public async Task SucceedWithCreated_WhenTheNameIsExactlyFiftyCharacters_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, @event.Id, new string('a', 50));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheNameIsFiftyOneCharacters_ForPost()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PostAsync(client, @event.Id, new string('a', 51));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task ReturnOnlyTheAssignedEventsGroups_WhenADirectorListsGroups_ForGetCollection()
    {
        Event assigned = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        Group visible = await _factory.CreateGroupAsync(assigned.Id);
        await _factory.CreateGroupAsync(other.Id);
        using HttpClient client = DirectorClient(assigned.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, "/api/groups");

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] ids = [.. document.RootElement.GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];
        Assert.Equal([visible.Id.ToString()], ids);
    }

    /// <remarks>
    /// Sends the query <c>ApiGroupClient.ListAsync</c> sends (P7-3, #147). Seeded out of order, with a SortOrder tie
    /// ("Bravo" and "Alpha" at 1) that only the Name tie-breaker settles, on an Event with another Event's Group beside it.
    /// </remarks>
    [Fact]
    public async Task ReturnTheEventsGroupsBySortOrderThenName_WhenFilteredByEvent_ForGetCollection()
    {
        Event @event = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        await _factory.CreateGroupAsync(@event.Id, "Charlie", sortOrder: 2);
        await _factory.CreateGroupAsync(@event.Id, "Bravo", sortOrder: 1);
        await _factory.CreateGroupAsync(@event.Id, "Zulu", sortOrder: 0);
        await _factory.CreateGroupAsync(@event.Id, "Alpha", sortOrder: 1);
        await _factory.CreateGroupAsync(other.Id, "Elsewhere", sortOrder: 0);
        using HttpClient client = AdminClient();
        string filter = Uri.EscapeDataString($"equals(eventId,'{@event.Id}')");

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"/api/groups?filter={filter}&sort=sortOrder,name&page[size]=9999");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] names =
        [
            .. document.RootElement.GetProperty("data").EnumerateArray()
                .Select(e => e.GetProperty("attributes").GetProperty("name").GetString()!)
        ];
        Assert.Equal(["Zulu", "Alpha", "Bravo", "Charlie"], names);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorReadsAGroupOnAnotherEvent_ForGetSingle()
    {
        Event assigned = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(other.Id);
        using HttpClient client = DirectorClient(assigned.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/groups/{group.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task StoreTheNewName_WhenAnAssignedDirectorRenamesTheirGroup_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(@event.Id, "Den 1");
        using HttpClient client = DirectorClient(@event.Id);

        HttpResponseMessage response = await PatchAsync(client, group.Id, "Den 5");

        Assert.True(response.IsSuccessStatusCode, $"Expected success but got {(int)response.StatusCode}.");
        Assert.Equal("Den 5", await StoredNameAsync(client, group.Id));
    }

    [Theory]
    [InlineData("Den 4")]
    [InlineData("den 4")]
    [InlineData("DEN 4")]
    [InlineData("  Den 4  ")]
    public async Task RejectWithConflict_WhenTheNewNameIsAlreadyTakenOnTheEvent_ForPatch(string name)
    {
        Event @event = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(@event.Id, "Den 3");
        await _factory.CreateGroupAsync(@event.Id, "Den 4");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, group.Id, name);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("/data/attributes/name", await ErrorPointerOfAsync(response));
        Assert.Equal("Den 3", await StoredNameAsync(client, group.Id));
    }

    [Fact]
    public async Task Succeed_WhenOnlyTheCaseOfTheGroupsOwnNameChanges_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(@event.Id, "den 1");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, group.Id, "Den 1");

        Assert.True(response.IsSuccessStatusCode, $"Expected success but got {(int)response.StatusCode}.");
        Assert.Equal("Den 1", await StoredNameAsync(client, group.Id));
    }

    [Fact]
    public async Task Succeed_WhenTheNewNameIsTakenOnlyOnAnotherEvent_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(@event.Id, "Den 3");
        await _factory.CreateGroupAsync(other.Id, "Den 4");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, group.Id, "den 4");

        Assert.True(response.IsSuccessStatusCode, $"Expected success but got {(int)response.StatusCode}.");
        Assert.Equal("den 4", await StoredNameAsync(client, group.Id));
    }

    [Fact]
    public async Task TrimTheName_WhenTheNewNameHasSurroundingWhitespace_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(@event.Id, "Den 1");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, group.Id, "  Webelos Patrol  ");

        Assert.True(response.IsSuccessStatusCode, $"Expected success but got {(int)response.StatusCode}.");
        Assert.Equal("Webelos Patrol", await StoredNameAsync(client, group.Id));
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenTheNewNameIsFiftyOneCharacters_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(@event.Id, "Den 1");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, group.Id, new string('a', 51));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("Den 1", await StoredNameAsync(client, group.Id));
    }

    [Fact]
    public async Task RejectWithNotFound_WhenAdminRenamesAGroupThatDoesNotExist_ForPatch()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await PatchAsync(client, Guid.NewGuid(), "Den 1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorUpdatesAGroupOnAnotherEvent_ForPatch()
    {
        Event assigned = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(other.Id);
        using HttpClient client = DirectorClient(assigned.Id);
        var body = new
        {
            data = new { type = "groups", id = group.Id.ToString(), attributes = new { name = "Renamed" } }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/groups/{group.Id}", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorDeletesAGroupOnAnotherEvent_ForDelete()
    {
        Event assigned = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        Group group = await _factory.CreateGroupAsync(other.Id);
        using HttpClient client = DirectorClient(assigned.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/groups/{group.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private HttpClient AdminClient() =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.AdminRoleClaim()]);

    private HttpClient DirectorClient(Guid eventId) =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.DirectorRoleClaim(eventId)]);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid eventId, string name) =>
        SendAsync(client, HttpMethod.Post, "/api/groups", new
        {
            data = new { type = "groups", attributes = new { eventId, name } }
        });

    private static Task<HttpResponseMessage> PatchAsync(HttpClient client, Guid groupId, string name) =>
        SendAsync(client, HttpMethod.Patch, $"/api/groups/{groupId}", new
        {
            data = new { type = "groups", id = groupId.ToString(), attributes = new { name } }
        });

    private static async Task<string?> StoredNameAsync(HttpClient client, Guid groupId)
    {
        using HttpResponseMessage read = await SendAsync(client, HttpMethod.Get, $"/api/groups/{groupId}");
        return (await AttributesOfAsync(read)).GetProperty("name").GetString();
    }

    private static async Task<JsonElement> AttributesOfAsync(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("data").GetProperty("attributes").Clone();
    }

    private static async Task<string?> ErrorPointerOfAsync(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("errors")[0].GetProperty("source").GetProperty("pointer").GetString();
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string requestUri, object? body = null)
    {
        using var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));

        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        }

        return await client.SendAsync(request);
    }
}
