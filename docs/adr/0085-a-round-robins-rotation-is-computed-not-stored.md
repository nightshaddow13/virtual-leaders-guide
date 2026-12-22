# A Round Robin's rotation is computed on read, not stored; Api serves it from a read endpoint

Phase 7 (#144) planned a `Stops` table with one row per Group per Session, filled by a server-side generate action
(ADR-0065) and kept in step with participation and timing by patch rules (a removed Group deletes its Stops, a
removed Station turns its Stops into Free Time, trimmed Sessions delete theirs). Before any Stop existed we chose
the other way: Api works the grid out on every read of `GET /api/roundRobinGrids/{roundRobinId}` from the Round
Robin's timing, its Stations and its Groups, using #144's algorithm (`M = max(|S|, |G|)`, Stations padded to `M`
with Free Time, `Stop(group i, session t) = S_padded[(i + t) mod M]`), and returns it resolved: Sessions with UTC
start and end, Stations with name and order, and one row per Group with a cell per Session.

This is ADR-0062's reasoning extended from Sessions to Stops. The deciding case is the same: the day changes, and
the grid should follow with no write step. With stored Stops every change to participation or timing needs its own
patch rule, each a place for the stored grid to drift from the plan, and a Generate button fills what a read could
just have shown.

## Considered options

- **Stored Stops with a generate action (the #144 plan)** - rejected: three patch rules and a Generate step to
  reproduce what a pure function of three tables already gives. It would also have needed the confirm-on-regenerate
  flow (P7-14) just to protect edits nobody can yet make.
- **Compute in Web** - rejected: the public guide (P7-15) is a second consumer, and one projection in Api serves
  both.

## Consequences

- There is no Generate, and P7-12 (#156) shrinks to the two warnings (surplus Groups; more Sessions than the cycle).
- The patch rules cost no code: a Group leaving drops its row, a removed Station changes its cells, trimmed Sessions
  disappear. Reaping a Section needs nothing beyond ADR-0064's Station cascade.
- Hand swaps (P7-13, #157) and regenerate-over-edits (P7-14, #158) are not possible on a purely computed grid:
  remembering a swap needs storage. They will need an override store, designed when P7-13 is planned. That is the
  trade this decision makes: the default grid is free, and exceptions will pay for themselves.
- Supersedes ADR-0065; amends ADR-0063 (Free Time is a padding slot, not a null column) and ADR-0064 (no Stop half).
