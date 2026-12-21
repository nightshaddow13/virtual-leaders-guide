---
status: answers the per-resource write question ADR-0031 deferred, for every Phase 7 resource at once - the same
  call ADR-0059 made for InfoPage and ADR-0069 for Activity; amended by P7-9 (#153) - child resources share RoundRobinAccessPolicy
---

# A Director may fully edit an Event's Groups and Round Robins, the same call as ADR-0059 and ADR-0069

Phase 7 (#144) adds five Event-scoped resources: Group, Round Robin, a Round Robin's participating Stations
(`RoundRobinStations`), its participating Groups (`RoundRobinGroups`), and its Stops. All five are Event content,
not Event details, so a Director assigned to the Event may create, read, update and delete them, exactly as an
Admin may. Each resource's access policy defines `CanWrite` as `EventAccessPolicy.CanRead`, not
`EventAccessPolicy.CanUpdate` (which stays Admin-only per ADR-0031).

The reason is the one ADR-0069 gives for Activity: the Director runs their assigned Event's Leaders Guide day to
day, and naming dens and arranging their rotation is that work.

Recorded once for the whole phase rather than once per resource, because there is no resource among the five for
which a different answer is plausible: a Director who could arrange a Round Robin but not name the Groups in it
could not finish the job. `GroupAccessPolicy` (P7-2, #146) is the first to codify it; later Phase 7 resources, and
the generation endpoint's own check (ADR-0065), cite this ADR.

Deletes carry no separate carve-out, for the reason ADR-0059 gives: ADR-0045's shared confirm dialog is the
protection against accidental loss, not an API-level role split.

## Amendment (P7-9, #153)

A Round Robin's child resources (`RoundRobinStations` now, `RoundRobinGroups` and `Stops` later) share
`RoundRobinAccessPolicy` rather than each getting a near-identical class. Their rule is the Round Robin's, word for
word: they are part of its content, and their Event is its Event. `GroupAccessPolicy` stays separate, because a
Group belongs to the Event and not to one Round Robin.
