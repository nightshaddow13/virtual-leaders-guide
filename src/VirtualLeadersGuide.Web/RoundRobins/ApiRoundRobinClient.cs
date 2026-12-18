using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.JsonApi;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Thin HTTP client over Api's <c>/api/roundRobins</c> JSON:API resource (P7-6, #150).</summary>
/// <remarks>
/// Mirrors <see cref="ApiInfoPagePlacementClient"/>'s shape: typed outcomes for the expected non-2xx responses and
/// <see cref="RoundRobinDataUnavailableException"/> for everything else. Create, update (P7-7, #151) and single
/// read - Delete arrives with P7-8 (#152). The Event's whole list is read through
/// <see cref="ApiPlacementClient.GetTreeForEventAsync"/>, which already loads every other screen-shaping resource.
/// </remarks>
public sealed class ApiRoundRobinClient(InternalApiClient apiClient)
{
    private const string JsonApiMediaType = "application/vnd.api+json";
    private const string RoundRobinsPath = "/api/roundRobins";
    private const string ResourceType = "roundRobins";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Creates a Round Robin on the screen named by <paramref name="tabId"/> and <paramref name="subTabId"/>.</summary>
    /// <param name="tabId">The owning Tab, or the parent Tab of <paramref name="subTabId"/>.</param>
    /// <param name="subTabId">The owning Sub Tab, or <see langword="null"/> for the bare Tab's screen.</param>
    /// <param name="name">The grid's heading; blank is stored as none.</param>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="RoundRobinWriteOutcome.Success"/> with the created Round Robin; <see cref="RoundRobinWriteOutcome.Forbidden"/>;
    /// <see cref="RoundRobinWriteOutcome.Invalid"/> with the Api's message for each offending field; <see cref="RoundRobinWriteOutcome.SlotHasInfoPage"/>;
    /// or <see cref="RoundRobinWriteOutcome.AlreadyExists"/>.
    /// </returns>
    public async Task<(RoundRobinWriteOutcome Outcome, RoundRobinDto? RoundRobin, IReadOnlyList<FormError> Errors)> CreateAsync(
        Guid tabId, Guid? subTabId, string? name, DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes,
        int sessionCount, CancellationToken cancellationToken)
    {
        var body = new TierDocument<RoundRobinAttributesDto>
        {
            Data = new TierResourceObject<RoundRobinAttributesDto>
            {
                Type = ResourceType,
                Attributes = new RoundRobinAttributesDto
                {
                    TabId = tabId,
                    SubTabId = subTabId,
                    Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                    StartsAt = startsAt,
                    SessionMinutes = sessionMinutes,
                    ChangeoverMinutes = changeoverMinutes,
                    SessionCount = sessionCount
                }
            }
        };
        using var request = NewRequest(HttpMethod.Post, RoundRobinsPath, body);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (RoundRobinWriteOutcome.Forbidden, null, []);
            case HttpStatusCode.UnprocessableEntity:
                return (RoundRobinWriteOutcome.Invalid, null, await ReadFieldErrorsAsync(response, cancellationToken));
            case HttpStatusCode.Conflict:
                string? code = await ErrorDocument.ReadCodeAsync(response, JsonOptions, cancellationToken);
                return code switch
                {
                    PlacementErrorCodes.SlotHasInfoPage => (RoundRobinWriteOutcome.SlotHasInfoPage, null, []),
                    PlacementErrorCodes.RoundRobinExists => (RoundRobinWriteOutcome.AlreadyExists, null, []),
                    _ => throw Unexpected(response)
                };
        }

        EnsureExpectedStatus(response, HttpStatusCode.Created);
        var created = await ReadAsync<TierDocument<RoundRobinAttributesDto>>(response, cancellationToken);
        return (RoundRobinWriteOutcome.Success, ToDto(created.Data), []);
    }

    /// <summary>Changes a Round Robin's name and timing (P7-7, #151). The screen it sits on can't change.</summary>
    /// <param name="id">The Round Robin's id.</param>
    /// <param name="name">The grid's heading; blank is stored as none.</param>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP calls.</param>
    /// <returns>
    /// <see cref="RoundRobinWriteOutcome.Success"/> with the Round Robin as stored; <see cref="RoundRobinWriteOutcome.Forbidden"/>;
    /// <see cref="RoundRobinWriteOutcome.Invalid"/> with the Api's message for each offending field; or
    /// <see cref="RoundRobinWriteOutcome.NotFound"/>.
    /// </returns>
    /// <remarks>
    /// Api answers 200 with the resource when it changed something the caller didn't send (a trimmed name) and 204
    /// otherwise, so a 204 is followed by a read: the caller always gets back what is actually stored. A 404 on that
    /// read means the Round Robin was deleted in between. A blank <paramref name="name"/> is sent as an empty string,
    /// not null: nulls are left out of the body, which would leave the stored name untouched instead of clearing it.
    /// </remarks>
    public async Task<(RoundRobinWriteOutcome Outcome, RoundRobinDto? RoundRobin, IReadOnlyList<FormError> Errors)> UpdateAsync(
        Guid id, string? name, DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes, int sessionCount,
        CancellationToken cancellationToken)
    {
        var body = new TierDocument<RoundRobinAttributesDto>
        {
            Data = new TierResourceObject<RoundRobinAttributesDto>
            {
                Type = ResourceType,
                Id = id.ToString(),
                Attributes = new RoundRobinAttributesDto
                {
                    Name = string.IsNullOrWhiteSpace(name) ? "" : name.Trim(),
                    StartsAt = startsAt,
                    SessionMinutes = sessionMinutes,
                    ChangeoverMinutes = changeoverMinutes,
                    SessionCount = sessionCount
                }
            }
        };
        using var request = NewRequest(HttpMethod.Patch, $"{RoundRobinsPath}/{id}", body);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (RoundRobinWriteOutcome.Forbidden, null, []);
            case HttpStatusCode.NotFound:
                return (RoundRobinWriteOutcome.NotFound, null, []);
            case HttpStatusCode.UnprocessableEntity:
                return (RoundRobinWriteOutcome.Invalid, null, await ReadFieldErrorsAsync(response, cancellationToken));
            case HttpStatusCode.OK:
                var updated = await ReadAsync<TierDocument<RoundRobinAttributesDto>>(response, cancellationToken);
                return (RoundRobinWriteOutcome.Success, ToDto(updated.Data), []);
        }

        EnsureExpectedStatus(response, HttpStatusCode.NoContent);
        (RoundRobinReadOutcome readOutcome, RoundRobinDto? stored) = await GetAsync(id, cancellationToken);
        return readOutcome switch
        {
            RoundRobinReadOutcome.Success => (RoundRobinWriteOutcome.Success, stored, []),
            RoundRobinReadOutcome.Forbidden => (RoundRobinWriteOutcome.Forbidden, null, []),
            _ => (RoundRobinWriteOutcome.NotFound, null, [])
        };
    }

    /// <summary>Reads one Round Robin.</summary>
    /// <param name="id">The Round Robin's id.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns><see cref="RoundRobinReadOutcome.Success"/> with it, or <see cref="RoundRobinReadOutcome.Forbidden"/> / <see cref="RoundRobinReadOutcome.NotFound"/>.</returns>
    public async Task<(RoundRobinReadOutcome Outcome, RoundRobinDto? RoundRobin)> GetAsync(
        Guid id, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Get, $"{RoundRobinsPath}/{id}");
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (RoundRobinReadOutcome.Forbidden, null);
            case HttpStatusCode.NotFound:
                return (RoundRobinReadOutcome.NotFound, null);
        }

        EnsureExpectedStatus(response, HttpStatusCode.OK);
        var document = await ReadAsync<TierDocument<RoundRobinAttributesDto>>(response, cancellationToken);
        return (RoundRobinReadOutcome.Success, ToDto(document.Data));
    }

    /// <summary>Maps one wire-format resource to a <see cref="RoundRobinDto"/> - shared with <see cref="ApiPlacementClient"/>'s tree load.</summary>
    /// <param name="resource">A resource object read from <c>/api/roundRobins</c>.</param>
    /// <returns>The DTO.</returns>
    internal static RoundRobinDto ToDto(TierResourceObject<RoundRobinAttributesDto> resource) => new()
    {
        Id = Guid.Parse(resource.Id!),
        TabId = resource.Attributes!.TabId!.Value,
        SubTabId = resource.Attributes.SubTabId,
        Name = resource.Attributes.Name,
        StartsAt = resource.Attributes.StartsAt!.Value,
        SessionMinutes = resource.Attributes.SessionMinutes!.Value,
        ChangeoverMinutes = resource.Attributes.ChangeoverMinutes!.Value,
        SessionCount = resource.Attributes.SessionCount!.Value
    };

    private static HttpRequestMessage NewRequest(HttpMethod method, string uri) =>
        NewRequest<object>(method, uri, null);

    private static HttpRequestMessage NewRequest<TBody>(HttpMethod method, string uri, TBody? body)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        }

        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await apiClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not AuthorizationDataUnavailableException && !cancellationToken.IsCancellationRequested)
        {
            throw new RoundRobinDataUnavailableException("The Round Robin store (Api) is unreachable.", ex);
        }
    }

    private static void EnsureExpectedStatus(HttpResponseMessage response, params ReadOnlySpan<HttpStatusCode> expected)
    {
        if (!expected.Contains(response.StatusCode))
        {
            throw Unexpected(response);
        }
    }

    private static RoundRobinDataUnavailableException Unexpected(HttpResponseMessage response) =>
        new($"The Round Robin store (Api) returned an unexpected {(int)response.StatusCode} response.",
            new HttpRequestException(response.ReasonPhrase));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken))!;

    /// <remarks>Each error becomes a <see cref="FormError"/> on the field its pointer ends in, worded with the Api's own detail (or title), so a rejection the client check let through reads the same as one it caught.</remarks>
    private static async Task<IReadOnlyList<FormError>> ReadFieldErrorsAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ErrorDocument document = await ReadAsync<ErrorDocument>(response, cancellationToken);
        List<FormError> fieldErrors = [];
        foreach (ErrorObject error in document.Errors)
        {
            if (error.Source?.Pointer is { } pointer)
            {
                fieldErrors.Add(new FormError(
                    pointer[(pointer.LastIndexOf('/') + 1)..],
                    error.Detail ?? error.Title ?? "Check this value and try again."));
            }
        }

        return fieldErrors;
    }
}
