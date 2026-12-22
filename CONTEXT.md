# Virtual Leaders Guide

A platform for managing event Leaders Guides: an Admin/Director dashboard for creating and editing Events, each
of which has its own passcode-gated public Leaders Guide with a schedule, a map, and info pages.

## Language

**Event**:
The top-level thing an Admin creates one per gathering. Generic on purpose — covers any themed gathering
(splash-themed, spooky-themed, etc.), not just "-oree"-style scouting events. The specific flavor/theme is just
Event.Name, not a distinct concept. Name is a display label and may repeat across Events (see Slug for the
part of an Event that must be unique).
_Avoid_: Camporee, Jamboree, Gathering (these are event *themes*, not the canonical noun)

**Slug**:
The URL-safe identifier for an Event's public route (`yourdomain.com/e/{slug}`). Auto-derived from Name but
editable, and unique across all Events — unlike Name, which is just a display label and may repeat.
_Avoid_: Route, Path, Key

**Activity**:
A single thing happening at an Event (e.g. "Opening Ceremony", "Aquatics Rotation"). Has a Name and a
Description (rich text — see InfoPage's markdown mechanism, which Description shares) and belongs to exactly
one Event. A scheduled time and a Location are additions a later phase makes to this same concept — an
Activity is real and listable before it has either.
_Avoid_: ScheduleItem (describes storage shape, not the domain concept), Session (now taken — see Session —
and was already a poor fit here, reading as a conference term)

**Page**:
A general concept for a piece of content attached to an Event's Leaders Guide. Has subtypes for different kinds
of content; only one subtype exists today.
_Avoid_: ContentPage (redundant — a page's job is content)

**InfoPage**:
A Page subtype holding free-form markdown content (About, Packing List, FAQ, etc.), authored and stored as data
through the dashboard — not checked-in `.md` files, so updates don't require a redeploy — via the same
markdown mechanism Activity's Description shares. The only Page subtype that exists today — the Page/InfoPage
split exists specifically to leave room for future subtypes (e.g. a map page, a schedule page) without
renaming the base concept later. Placed at most once, via a Placement under a Tab (optionally a Sub Tab) — never
a Section or Sub Section, since an InfoPage is a whole page, not a heading-level item within one; see Placement. May
exist with no Placement at all — "written but not yet placed" is a normal state, not a draft one. No title is
unique, even within one Event — an InfoPage is reached by picking its Placement's Tab, not by its title, so
two InfoPages on the same Event may share a title (e.g. a per-Tab "Schedule").
_Avoid_: ContentPage

**Tier**:
The general term for a Tab, Sub Tab, Section, or Sub Section — the four grouping levels a Placement can set.
Not separately authored; all four share one lifecycle: created inline the moment a name is typed while
placing an Activity or InfoPage, deleted the moment nothing places anything under them anymore (a Tab or Sub Tab
that owns a Round Robin is kept alive by it; a Section or Sub Section never is), and never
renamable (typing a different name creates a different Tier, it doesn't rename the existing one).
_Avoid_: Grouping, Category (both were informal working terms before this glossary entry existed)

**Tab**:
A required, top-level grouping an Activity or InfoPage is placed under — the navigation unit a visitor picks
between (e.g. "Morning", "Afternoon"). Scoped to one Event. Not separately authored: created inline the
moment someone types a new name while placing something, and deleted the moment nothing places anything
under it — directly, or indirectly via a Sub Tab/Section/Sub Section that only exists under it — anymore, unless
it owns a Round Robin, which keeps it alive.
_Avoid_: Category (an earlier three-tier draft of this model used Category for what is now Sub Tab)

**Sub Tab**:
An optional second-level navigation grouping, scoped to one Tab (e.g. "Round Robin" under "Morning"). Same
lazy-create, auto-delete lifecycle as Tab, including being kept alive by a Round Robin it owns. Independent of Section — a Placement may set a Sub Tab with no
Section, or a Section with no Sub Tab; neither blocks the other.
_Avoid_: Category (an earlier three-tier draft of this model used Category for this tier)

**Section**:
An optional page-structure grouping for an Activity Placement — a heading wherever it's placed, not a
navigation unit. Scoped to whichever immediate parent the Placement gives it: the bare Tab, when that
Placement has no Sub Tab, or that specific Sub Tab, when it does — so the same name typed under two different
Sub Tabs (or under a Tab both with and without a Sub Tab) creates two distinct Sections, not one shared
across them. Same lazy-create, auto-delete lifecycle as Tab. **Never set on an InfoPage's Placement** — an
InfoPage is a whole page, not a heading-level item sitting within one.
_Avoid_: Sub Category (an earlier three-tier draft of this model used Sub Category for this tier)

**Sub Section**:
An optional sub-heading nested one level under a Section — the deepest tier; nothing nests under it. Scoped
to its Section, so it inherits Section's InfoPage restriction: **never set on an InfoPage's Placement**.
_Avoid_: Sub Category (an earlier three-tier draft of this model had no fourth level)

**Round Robin**:
A timed rotation plan owned by exactly one Tab or Sub Tab, cycling an Event's Groups through that page's
participating Sections (see Station) across a series of Sessions. Renders as a block atop that Tab/Sub Tab's
existing Activities screen — not a distinct screen of its own (see Section's Placement-scoping and Tier). At
most one Round Robin per Tab/Sub Tab path; an Event has as many Round Robins as it has such pages (e.g. one
for morning, another for afternoon). Keeps its Tab or Sub Tab alive even with no Activities under it, and makes
that screen an Activities screen, so an InfoPage can't be placed there and a screen holding an InfoPage can't get one.
_Avoid_: Rotation (informal shorthand for the grid's contents, not the plan itself), Schedule (reserved for
the Event-wide concept a later phase owns — see the roadmap gap issue, #45)

**Group**:
A named unit that rotates as one through a Round Robin (e.g. "Den 1"). Scoped to an Event and shared by every
Round Robin on that Event, so the same Group rotating in a morning Round Robin and an afternoon one is a
single row, not two. Today a bare name (a stub); a later phase backs a Group with an account or an account
grouping, at which point a Group may contain other Groups.
_Avoid_: Den, Patrol (program-specific — this app stays theme-neutral, see Event), Team, Crew

**Session**:
One timed slot in a Round Robin, identified by its ordinal ("Session 1", "Session 2"). Not separately
authored and not a stored row: a Round Robin holds a start time, a session duration, a Changeover and any
Breaks, and every Session's clock time is computed from them — re-timing a day that ran late is one edit, not one
edit per remaining Session.
_Avoid_: Slot, Round, Period

**Changeover**:
The time Groups get to move from one Session to the next. The same at every gap between Sessions, unless a Break
replaces it at that gap.

**Break**:
A named pause between two Sessions, taken by every Group at once, replacing the Changeover at that gap. Not a
Session and holds no Stops. A Round Robin has at most one Break per gap, never one after its last Session, and a
Break with no label reads "Break".
_Avoid_: Recess, Intermission

**Station**:
The role a Section plays inside a Round Robin: one place a Group is sent for one Session. A Section is a
Station only in whichever Round Robins choose to include it; being a Section does not make it one anywhere
else, and a Round Robin never keeps a Section alive on its own (see Section's lazy-create/auto-delete
lifecycle, which a Round Robin's participation does not override).

**Stop**:
One Group's assignment for one Session of a Round Robin — a single cell of the grid. Names either a Station or
Free Time, never more than one Group. Not a stored row: computed from the Round Robin's Stations, Groups and
Session count, like a Session.
_Avoid_: Assignment (already taken by Placement and Grant, each a different shape of "attaches one thing to
another"), Slot, Cell

**Free Time**:
A Stop with no Station, produced when a Round Robin has more Groups than Stations. Not an Activity, not a
Section, and never separately authored — purely the absence of a Station on a Stop.

**Placement**:
An Activity's or InfoPage's appearance under a specific Tab and, optionally, a Sub Tab. An Activity's
Placement may go two levels deeper still — a Section and, under that, a Sub Section — but an InfoPage's
Placement never does, since an InfoPage is a whole page, not a heading-level item sitting within one (see
InfoPage). A Tab, or a Tab › Sub Tab, renders as one of two exclusive screens: either its Activities (organized
by their Sections/Sub Sections) or exactly one InfoPage — never both, and never more than one InfoPage. The bare
Tab is its own screen, separate from each of its Sub Tabs. An InfoPage has at most one Placement. An Activity may
have several (e.g. offered morning and afternoon), each carrying its own SortOrder, and never the same exact path
twice. That SortOrder orders it only among Placements at exactly the same path (same Tab, Sub Tab, Section and
Sub Section); Placements at different paths, even of the same Activity, never affect each other's order. An
Activity may have no Placement yet (just created), but once placed it can't be un-placed back to none by
removing a Placement; only deleting the Activity takes it to zero. An InfoPage can be un-placed again.
_Avoid_: Assignment, Slot (Slot reads time-based)

**Facility**:
A physical property where Events happen — a camp, retreat center, or any other venue — created and managed
independently of any Event, and persisting across as many Events (and years) as reuse it. Has a Name and a
Facility Type. An Event may be assigned any number of Facilities, and a Facility any number of Events; neither
owns the other. Distinct from Event: a Facility is the place, an Event is the gathering held there. Deleting a
Facility removes everything within it.
_Avoid_: Camp (a Facility Type *value*, not this concept — a Facility might be a hotel or community center
instead), Venue, Site (already avoided for Leaders Guide)

**Facility Type**:
A freeform label for what kind of property a Facility is (e.g. `Camp`, or something custom for a one-off
event held somewhere that isn't camp property at all). Created inline the first time it's typed while
creating or editing a Facility, offered by autofill afterward, and scoped globally across every Facility
(Facility itself isn't Event-scoped). Unlike Tier, never auto-deleted or otherwise reaped once nothing
references it (ADR-0071) — Tier's lazy-create/auto-delete lifecycle exists for reasons (a stable id for an
attached photo, a parent-scoping rule) that don't apply to a Facility Type.
_Avoid_: Category

**Location**:
The general concept for a physical place within a Facility that an Activity can happen at — a Building, Room,
Program Area, or Campsite (see each). This is the concept Activity's own definition forward-references: an
Activity's Location is optional and set independently of its Name/Description. A Campsite Area is never a
Location — it only organizes Campsites and is not itself a place an Activity can happen. Checklists and
tracking against a Location are a later phase's addition to this same concept — a Location is real and usable
as an Activity's attachment point before it has either.
_Avoid_: Venue, Spot

**Building**:
A Location belonging to one Facility, either directly or nested under one of that Facility's Program Areas
(e.g. a boathouse within a "Waterfront" Program Area) — never both. Holds zero or more Rooms. May be
multipurpose — the app imposes no fixed-purpose category on a Building — and, unlike Room, a Building may
itself be an Activity's Location directly (e.g. an Activity held generally "at the Dining Hall" rather than
in one specific Room of it).
_Avoid_: Structure

**Room**:
A Location belonging to one Building — the finer-grained place within it an Activity can attach to instead of
the whole Building.
_Avoid_: Space

**Program Area**:
A Location belonging directly to a Facility, never nested inside a Building — a dedicated activity space
(e.g. "Archery Range", "Aquatics"). May itself contain Buildings (e.g. a boathouse within "Waterfront") — see
Building. Sub-dividing a Program Area into sub-units, and categorizing Program Areas, are later phases'
additions to this same concept — a Program Area is real and usable as a Location before it has either.
_Avoid_: Area (too generic — collides with Campsite Area)

**Campsite**:
A Location belonging directly to a Facility, optionally grouped under a Campsite Area. Sub-dividing a
Campsite into individual sites/plots within it is a later phase's addition to this same concept — a Campsite
is real and usable as a Location before it has any.
_Avoid_: Site (already avoided for Leaders Guide), Camp (that's a Facility Type value, not this concept)

**Campsite Area**:
An optional grouping of a Facility's Campsites (e.g. "Eagle Loop") for organization and navigation only —
never itself a Location an Activity can attach to.
_Avoid_: Section (already a distinct Activity page-structure Tier), Zone

**Passcode**:
A single shared secret for an Event (one value at a time, editable by an Admin — no rotation history), visible
in full to an assigned Director, entered by a visitor to unlock read access to that event's Leaders Guide. Not
tied to an individual identity — anyone with the passcode gets the same access. Auto-generated (two common
words, e.g. `TigerLantern`) the moment an Event is created, so every Event has a working Passcode immediately —
never blank, unlike waiting on an Admin to set one.
_Avoid_: AccessCode, SiteCode

**Starts at / Ends at**:
When an Event runs — each a specific date *and* time, not a bare calendar day. Both optional, but Ends at
requires Starts at; "ends June 14, start unknown" isn't a real state. Ends at is always strictly after Starts
at, so a single-day Event is one whose two instants fall on the same day, not one where they're equal.
Recorded from the clock of whoever entered them and shown to each person in their own local time — there's
no venue timezone to anchor them to yet (see ADR-0043).
_Avoid_: Start date / End date (they carry a time too), Schedule, Duration, Dates (as one field — they're two)

**Status**:
An Event's position in its lifecycle: `Draft` (the default for a new or duplicated Event — visible to any
Director already granted access, same as any other Status; an Admin chooses when to publish it by marking it
`Live`), `Live` (published; an Admin sets this manually, independent of Starts at/Ends at), `Past`
(automatic once a `Live` Event's Ends at elapses — never applies to an Event still in `Draft`, since nothing
was ever public to conclude), or `Cancelled` (manual, only reachable from `Live`, and terminal — the record
that a gathering stopped happening, not a way to hide a `Draft` that never had an audience). `Past` and
`Cancelled` are both one-way; the only path back is duplicating the Event into a fresh `Draft` (see
Duplicate). Deleting an Event is a separate, independent action available from any Status.
_Avoid_: Archived, Active/Inactive — "archived" is not a stored value here; it's informal shorthand for
"Status is `Past` or `Cancelled`," used only to describe hiding an Event from the default dashboard list.

**Duplicate**:
An Admin action that creates a new Event as a starting point from another's Starts at/Ends at (and any future
content) - never its Name, which the Admin always types fresh, same as Slug and Passcode, which are always
freshly generated. Always starts in `Draft` Status, regardless of the source's. Directors are never copied - a
Grant is a decision about one specific Event.
_Avoid_: Template, Clone, Copy (as the verb - this app says Duplicate)

**User**:
A person with a row in ASP.NET Core Identity's own table (`ApplicationUser`/`AspNetUsers`), keyed by email.
Created either on their first sign-in, or earlier by an Admin's Invite — a User can exist, and hold Roles,
before they've ever set a password (their row's `PasswordHash` is null until then; informally, "Credential"
refers to that password-related state on the same row, not a separate one — see ADR-0024).
_Avoid_: Account, Identity, Credential (as a separate concept — it's columns on this row, not another row)

**Role**:
A standing capability a User holds, independent of any Event — Admin or Director. Holding a Role is a fact
about the person, established once and never re-derived from anything else they hold. For Admin, holding
the Role already *is* full access to every Event, always — there's no further step. For Director, holding
the Role by itself grants nothing (see Director's _unscoped_ state) — actual access to a particular Event
comes from a separate Grant, layered on top. One User holds at most one Role-row per Role. Stored as a
`UserRole` row — the same table Grants use (see ADR-0035 for why the table/endpoint name predates this
split).
_Avoid_: Permission, Group (now the rotation unit — see Group). "Staff" is not a Role (see Staff).

**Staff**:
A User who holds any Role — Admin, or Director whether scoped or unscoped. A description of a User, never
itself a Role, a claim, or an API shape; a signed-in User holding no Role is not Staff.
_Avoid_: Employee, Member

**Grant**:
An Event-scoped extension of a held Role's authority onto one specific Event. Applies only to Director (and
future Event-scoped roles) — never Admin, whose Role already covers every Event with no separate step. A
Director may hold any number of Grants, including zero. Made by an Admin, from the Event being granted —
never the reverse — and only to a User who already holds the Director Role (see Invite for how that's
established). Stored as a `UserRole` row with a non-null `EventId`, exposed to Admins at `/api/roleGrants`.
Taking one away is **Removed**, from the Event, leaving the Role itself untouched.
_Avoid_: Assignment, Permission. Revoke or Delete (both are full teardowns of the User itself - see
Invite/Delete - a larger and different act than removing one Grant).

**Admin**:
A platform-wide Role: holding it already is full access — can create, edit, and delete any Event's content,
always, regardless of Director assignment, with no separate Grant step (see Role). A superset of what a
Director can do.
_Avoid_: Owner, SuperUser

**Admin allowlist**:
A config-driven list of emails, re-synced on every sign-in (ADR-0008): a listed email's User is promoted to
Admin on their next login, an unlisted email's User is demoted on theirs. Config is authoritative, not the
database — emptying the list demotes every Admin, with no special-casing to protect a "last Admin."
_Avoid_: Whitelist, seed list, bootstrap list (this isn't a one-time seed — it's re-checked every login)

**Director**:
A Role a User holds independent of any Event (see Role). Holding it alone grants nothing — a Director with
no Grants at all is **unscoped**, a normal and permanent state, not a waiting room (e.g. someone invited but
never assigned to an Event). Read access to a specific Event comes only from a Grant for that Event; what a
Director may *write* is decided per resource, not inherited from the Role itself — Event details (Name,
Slug, Passcode, Starts at, Ends at) are Admin-only to edit (ADR-0031). An Event can have multiple Directors, and one Director
can hold Grants for multiple Events. The Role itself is established exactly one way, by Invite; Grants are
added afterwards, from the Event, never the reverse (ADR-0035).
_Avoid_: Organizer, Admin (these are for the platform-level or generic role — Director is specifically
event-scoped). Platform-wide (reserved for Admin's Role, which behaves oppositely to an unscoped Director —
holding it grants everything, not nothing).

**Invite**:
An Admin creates a User by email before that person has ever signed in, and grants them the Director Role
immediately, unscoped (see Director) — delivered via an app-sent email with a password-setup link, not a
copyable link for the Admin to relay. Setting a password doesn't change what Role or Grants the person
holds; it only lets them sign in to exercise them. An Admin can revoke an un-activated Invite outright,
removing the User and anything (the Role, any Grants assigned before activation) attached to it. See Delete
for the equivalent teardown once the User has activated.
_Avoid_: Invitation link, copy-link invite

**Delete**:
An Admin permanently removes a User's account - the row itself, and every Role and Grant it holds (the
Director Role, and any Event-scoped Grants) - with no recovery path. Guarded against two targets: a User
holding the Admin Role (remove them from the Admin allowlist instead - the database row isn't the source of
truth there) and the signed-in Admin's own account (use Account settings' own flow instead). Distinct from
Revoke, which undoes an un-activated Invite specifically - the Users screen only ever offers Delete for an
activated account, Revoke for one that isn't, even though both end in the same row disappearing.
_Avoid_: Remove (already means taking away one Grant, leaving the Role and the rest of the User intact)

**Unlock**:
What a visitor does by entering a valid Passcode for an Event — the act itself, and the resulting state of
that visitor's browser having read access to that Event's Leaders Guide. Scoped to one Event and to one
visitor's browser (via a signed cookie, ADR-0003); unrelated to signing in, and never produces a User, Role,
or Grant — those are for Admin/Director identities only. A visitor is either unlocked for an Event or not;
there's no partial or expiring-before-the-cookie-expires state. The reverse implication does hold: a
signed-in Admin, or a Director holding a Grant for that specific Event, is already treated as unlocked for
it without entering the Passcode — read access they already hold by Role/Grant substitutes for the gate a
passcode-less visitor has to clear. This extends to any future Event-scoped role a signed-in User might hold
(e.g. a logged-in Participant, #44) the same way.
_Avoid_: Grant (already means an Admin-made, Event-scoped extension of a Director's Role — a fact about a
person with an identity; a visitor who unlocked a guide has none of that), Session, Access token, Login.

**Leaders Guide**:
The public-facing destination for an Event — what a visitor reaches after entering the Passcode. Contains the
Event's Activity schedule, map, and InfoPages. One Event has exactly one Leaders Guide. This is the platform's
namesake concept.
_Avoid_: Site, Microsite, Public Page
