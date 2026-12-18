---
status: amends ADR-0046 and ADR-0047 (P7-6, #150)
---

# A Round Robin keeps its Tab or Sub Tab alive, and makes the screen an Activities screen

ADR-0046 reaps a Tab or Sub Tab the instant nothing is placed under it. A Round Robin (#144) is owned by
exactly one Tab or Sub Tab, and a Director who removes the last Activity from that screen has not asked to
lose the rotation with it. We make a Round Robin a third kind of reference the reap respects: a Tab or Sub Tab
that owns a Round Robin is never reaped, even with no Placement and no child Tier under it.

The match is the exact screen (CONTEXT.md's Placement entry): a Round Robin on bare Tab "Saturday" keeps that
Tab alive but says nothing about its Sub Tabs, and a Round Robin on a Sub Tab keeps the Sub Tab alive and, as a
child that survives, its Tab too. Sections are unchanged: a Round Robin never keeps a Section alive (ADR-0064).

## The screen is an Activities screen (ADR-0047)

A screen with a Round Robin counts as Activities content even when it holds no Activity. Placing or moving an
InfoPage onto it is refused with the existing 409 `slot-has-activities`, and creating a Round Robin on a screen
that holds an InfoPage is refused with 409 `slot-has-infopage`. No new error code is needed: the Round Robin
screen *is* the Activities side of ADR-0047's exclusivity rule.

## Considered options

- **Let the reap delete the screen and the Round Robin with it** - rejected: removing an unrelated Activity
  would silently destroy a rotation the Director has authored.
- **Block removing the last Activity under a Round Robin's screen** - rejected, for the same reason ADR-0064
  rejected blocking a Section reap: it makes a Placement un-removable for a reason the Activity screen gives no
  visibility into.

## Consequences

- `TierReaper` and Web's `PlacementTreeModel` both treat a Round Robin at the exact screen as a live reference.
  They can't share code, so change one, change the other, and keep their paired test cases in step.
- A Tab or Sub Tab can now exist with no Activity and no InfoPage. The public guide may list it as an empty
  screen until P7-15 (#159) renders the grid there.
- Deleting an Event deletes its Round Robins before its Tabs and Sub Tabs, since both foreign keys restrict.
