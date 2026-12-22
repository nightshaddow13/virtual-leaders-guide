---
status: amends ADR-0062 (P7-18, #247); amended by VLG-1-7-19 (#248)
---

# A Break replaces the changeover and is computed into Session times, not stored as a Session

A real day has a snack break or a lunch between two Sessions. A Break (CONTEXT.md) is a named pause taken by every
Group at once. We store it as a `RoundRobinBreak` row (`RoundRobinId`, `AfterSession`, `Minutes`, `Label?`, unique on
`(RoundRobinId, AfterSession)`) and compute it into the clock times, rather than storing it as a Session or giving
Sessions their own rows.

A Break **replaces** the changeover at its gap; it is not added on top. Session times stay computed (ADR-0062):
`start(1) = StartsAt` and `start(n+1) = start(n) + SessionMinutes + gap(n)`, where `gap(n)` is the Break's `Minutes`
if a Break follows Session n and `ChangeoverMinutes` otherwise. Re-timing a late day is still one edit to `StartsAt`.

## Rules

- `AfterSession` is 1 to `SessionCount - 1`: there is no Break after the last Session.
- `Minutes` is 5 to 120. A Break may be shorter than the changeover it replaces; nothing forbids it, and the preview
  shows the effect.
- `Label` is optional, up to 40 characters, and reads "Break" when blank.
- A Break holds no Stops, so adding one changes none.
- The last Session must still end inside the Event, counting the Breaks (the same rule as P7-6, #150).
- Lowering `SessionCount` deletes every Break whose `AfterSession` is no longer before the last Session. The delete runs
  after the Round Robin saves; until then the arithmetic ignores any Break at or past the last Session, so a stray row
  can never change a time.

## Considered options

- **A Break as a Session row** - rejected: it would hold no Stops, so every grid, generation and swap path would need to
  skip it, and the Session count would stop meaning "columns of Stops".
- **A per-Session length override table (ADR-0062's second option)** - rejected: it re-times Sessions, not gaps, and a
  Break is the only exception anyone has asked for.
- **A Break added on top of the changeover** - rejected: Directors think "snack break 10:25-10:55", a clock window, not
  a changeover plus extra minutes.

## Consequences

- Every place that works out Session times (Api's `RoundRobinSchedule`, Web's `SessionSchedule`) takes the Breaks. They
  can't share code, so change one, change the other, and keep their paired test cases in step.
- Deleting a Round Robin, or an Event, deletes its Breaks: the foreign key cascades, and Event delete already bulk-deletes
  Round Robins.

## Amendment (VLG-1-7-19, #248)

Saved Breaks can be edited and removed from the same timing dialog.

- A Break's `AfterSession`, `Minutes` and `Label` can change. Its Round Robin never does.
- A move onto a gap that already has a Break is refused (409 `break-exists`), not merged. Two Breaks trading gaps in one
  save are refused too, since the first write would collide on the unique `(RoundRobinId, AfterSession)` index; to swap,
  remove one and add it again.
- Removing a Break gives its gap back to the changeover. No Stop changes.
- Every write is checked for fit on its own, against what is stored at that moment. The timing dialog therefore orders
  its saves so that no edit that ends up fitting is refused: removals, then changes that do not lengthen the day, then
  the Round Robin's own timing, then the remaining changes, then additions.

### Considered options

- **Delete and re-add for an edit** - rejected: a failed re-add would leave the Break stored nowhere.
- **One atomic endpoint taking the timing and its Breaks together** - rejected: it couples two resources and goes beyond
  plain JSON:API.
