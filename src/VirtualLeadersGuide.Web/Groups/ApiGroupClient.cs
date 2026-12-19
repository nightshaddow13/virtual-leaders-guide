using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.JsonApi;

namespace VirtualLeadersGuide.Web.Groups;

/// <summary>Thin HTTP client over Api's <c>/api/groups</c> JSON:API resource (P7-2, #146).</summary>
/// <remarks>
/// Mirrors <c>Activities.ApiActivityClient</c>: typed outcomes for expected non-2xx responses, and
/// <see cref="GroupDataUnavailableException"/> for everything else.
/// </remarks>
/// <param name="apiClient">Sends each request with the internal JWT <c>/api/*</c> requires.</param>
public sealed class ApiGroupClient(InternalApiClient apiClient)
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    /// <summary>The page size <see cref="ListAsync"/> asks for, since JsonApiDotNetCore returns only 10 Groups when none is given.</summary>
    private const int MaxFetch = 9999;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Lists every Group on the given Event, in the order they were added.</summary>
    /// <param name="eventId">The Event whose Groups to list.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// The Groups ordered by <see cref="GroupDto.SortOrder"/>, then Name (which only matters when two concurrent
    /// adds were given the same position), or an empty list on <see cref="GroupReadOutcome.Forbidden"/>.
    /// </returns>
    /// <remarks>Asks for one page of <see cref="MaxFetch"/>, as <c>ApiPlacementClient</c> does: an Event has tens of Groups at most.</remarks>
    /// <exception cref="GroupDataUnavailableException">Api is unreachable or answered with an unexpected status.</exception>
    public async Task<(GroupReadOutcome Outcome, IReadOnlyList<GroupDto> Groups)> ListAsync(
        Guid eventId, CancellationToken cancellationToken)
    {
        string filter = Uri.EscapeDataString($"equals(eventId,'{eventId}')");
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"/api/groups?filter={filter}&sort=sortOrder,name&page[size]={MaxFetch}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (GroupReadOutcome.Forbidden, []);
            case HttpStatusCode.OK:
                GroupCollectionDocument document =
                    (await response.Content.ReadFromJsonAsync<GroupCollectionDocument>(JsonOptions, cancellationToken))!;
                return (GroupReadOutcome.Success, [.. document.Data.Select(ToDto)]);
            default:
                throw new GroupDataUnavailableException(
                    $"The Group store (Api) returned an unexpected {(int)response.StatusCode} response.",
                    new HttpRequestException(response.ReasonPhrase));
        }
    }

    /// <summary>Creates a new Group at the end of the given Event's Groups.</summary>
    /// <param name="eventId">The Event this Group belongs to.</param>
    /// <param name="name">The Group's display Name.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// The outcome, with the created Group on <see cref="GroupWriteOutcome.Success"/> and <see langword="null"/> otherwise,
    /// and, on <see cref="GroupWriteOutcome.Invalid"/>, the JSON:API error pointers that say which field was rejected
    /// (<c>/data/attributes/eventId</c>, <c>/data/attributes/name</c>); empty otherwise.
    /// </returns>
    /// <exception cref="GroupDataUnavailableException">Api is unreachable or answered with an unexpected status.</exception>
    public async Task<(GroupWriteOutcome Outcome, GroupDto? Group, IReadOnlyList<string> Pointers)> CreateAsync(
        Guid eventId, string name, CancellationToken cancellationToken)
    {
        var body = new GroupDocument
        {
            Data = new GroupResourceObject
            {
                Type = "groups",
                Attributes = new GroupAttributesDto { EventId = eventId, Name = name }
            }
        };

        using HttpRequestMessage request = NewWriteRequest(HttpMethod.Post, "/api/groups", body);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (GroupWriteOutcome.Forbidden, null, []);
            case HttpStatusCode.Conflict:
                return (GroupWriteOutcome.Conflict, null, []);
            case HttpStatusCode.UnprocessableEntity:
                return (GroupWriteOutcome.Invalid, null, await ReadErrorPointersAsync(response, cancellationToken));
            case HttpStatusCode.Created:
                GroupDocument created = (await response.Content.ReadFromJsonAsync<GroupDocument>(JsonOptions, cancellationToken))!;
                return (GroupWriteOutcome.Success, ToDto(created.Data), []);
            default:
                throw new GroupDataUnavailableException(
                    $"The Group store (Api) returned an unexpected {(int)response.StatusCode} response.",
                    new HttpRequestException(response.ReasonPhrase));
        }
    }

    /// <summary>Renames a Group (P7-4, #148).</summary>
    /// <param name="id">The Group to rename.</param>
    /// <param name="name">The new display Name; trimmed before it is sent.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// The outcome and, on <see cref="GroupWriteOutcome.Invalid"/>, the JSON:API error pointers that say which field was
    /// rejected; empty otherwise. <see cref="GroupWriteOutcome.NotFound"/> means the Group no longer exists.
    /// </returns>
    /// <remarks>
    /// Sends only <c>name</c>: <c>eventId</c> is permanent and <c>sortOrder</c> is server-assigned, and sending either is
    /// a 422. Sends the trimmed name, and Api changes nothing else, so the stored name is the one sent and there is no
    /// read-back after a 204. A 200, which Api gives when it changed something the caller didn't send, is a success too.
    /// </remarks>
    /// <exception cref="GroupDataUnavailableException">Api is unreachable or answered with an unexpected status.</exception>
    public async Task<(GroupWriteOutcome Outcome, IReadOnlyList<string> Pointers)> RenameAsync(
        Guid id, string name, CancellationToken cancellationToken)
    {
        var body = new GroupDocument
        {
            Data = new GroupResourceObject
            {
                Type = "groups",
                Id = id.ToString(),
                Attributes = new GroupAttributesDto { Name = name.Trim() }
            }
        };

        using HttpRequestMessage request = NewWriteRequest(HttpMethod.Patch, $"/api/groups/{id}", body);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (GroupWriteOutcome.Forbidden, []);
            case HttpStatusCode.NotFound:
                return (GroupWriteOutcome.NotFound, []);
            case HttpStatusCode.Conflict:
                return (GroupWriteOutcome.Conflict, []);
            case HttpStatusCode.UnprocessableEntity:
                return (GroupWriteOutcome.Invalid, await ReadErrorPointersAsync(response, cancellationToken));
            case HttpStatusCode.OK:
            case HttpStatusCode.NoContent:
                return (GroupWriteOutcome.Success, []);
            default:
                throw new GroupDataUnavailableException(
                    $"The Group store (Api) returned an unexpected {(int)response.StatusCode} response.",
                    new HttpRequestException(response.ReasonPhrase));
        }
    }

    private static HttpRequestMessage NewWriteRequest(HttpMethod method, string path, GroupDocument body)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));
        request.Content = JsonContent.Create(body, options: JsonOptions);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        return request;
    }

    /// <remarks>Lets <see cref="AuthorizationDataUnavailableException"/> through unchanged, as <c>ApiActivityClient</c> does.</remarks>
    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await apiClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not AuthorizationDataUnavailableException && !cancellationToken.IsCancellationRequested)
        {
            throw new GroupDataUnavailableException("The Group store (Api) is unreachable.", ex);
        }
    }

    /// <remarks>An unreadable body yields no pointers rather than failing: the caller then shows its generic message.</remarks>
    private static async Task<IReadOnlyList<string>> ReadErrorPointersAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            ErrorDocument? document = await response.Content.ReadFromJsonAsync<ErrorDocument>(JsonOptions, cancellationToken);
            return document is null ? [] : [.. document.Errors.Select(error => error.Source?.Pointer).OfType<string>()];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static GroupDto ToDto(GroupResourceObject resource) => new()
    {
        Id = Guid.Parse(resource.Id!),
        EventId = resource.Attributes!.EventId!.Value,
        Name = resource.Attributes.Name!,
        SortOrder = resource.Attributes.SortOrder!.Value
    };
}
