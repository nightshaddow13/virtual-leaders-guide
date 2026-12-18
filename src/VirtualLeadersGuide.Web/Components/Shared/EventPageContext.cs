using VirtualLeadersGuide.Web.Events;

namespace VirtualLeadersGuide.Web.Components.Shared;

/// <summary>What <see cref="EventPageGate"/> hands its content once the viewer is cleared to see an Event.</summary>
/// <param name="Event">The Event the page is about.</param>
/// <param name="IsAdmin">Whether the viewer is an Admin (a Director sees "MY EVENTS" in the breadcrumb, an Admin "EVENTS").</param>
public sealed record EventPageContext(EventDto Event, bool IsAdmin);
