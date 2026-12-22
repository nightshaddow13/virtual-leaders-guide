---
status: amended by P2-26 (#241), P2-24 (#226) and P14-2 (#243) - see the added sections below
---

# Radzen Blazor (free `material` theme) replaces Bootstrap as the UI component library

P2-11 (#33) needed a component library for the dashboard work ahead (P2-9, P2-10, P3-3) instead of each
ticket deciding UI from scratch. ADR-0001 described the stack but never named a UI component library —
Bootstrap was only ever a `dotnet new blazor` template default, not a decision. We picked Radzen.Blazor
(MIT): the richest free component set (DataGrid w/ EF `IQueryable` support, Scheduler, Charts) among
MudBlazor / Microsoft FluentUI Blazor / Ant Design Blazor, closest to a Telerik/Kendo-style toolkit.

The ticket's original note assumed the `material3` theme. That's a **premium** Radzen Blazor Pro theme, not
in the free MIT package (`ThemeService.Themes.All` marks it `Premium = true`; there is no `material3*.scss` in
the package's `themes/`; `ThemeService.Embedded` excludes it, so `<RadzenTheme Theme="material3" />` resolves
to `css/material3-base.css` in this app's own `wwwroot`, which doesn't exist and 404s). We use the free
**`material`** base theme instead.

Colors, radius, and card elevation come from this project's own design-system tokens — not from Radzen's
`material` defaults, and not from hex values eyeballed off a wireframe sketch. The Claude Design project
**"Virtual Leaders Guide"** (`projectId c79dcd66-8d26-45ac-ae9e-7c09add75d91`, linked from issue #72) defines
a maintained `--vlg-*` OKLCH token system in its `styles.css` — full light/dark theme pairs, an explicit
"where each hue is allowed" table, and stated accessibility targets (body text ≥12:1, accent-on-surface
≥4.5:1). Its wireframe file's later turn, explicitly labeled *"2b is the direction,"* re-skins the shell
layout with those tokens: thin borders, `--vlg-radius`/`--vlg-radius-lg` corners, and the **soft**
`--vlg-shadow` — not the hard 3px-offset shadow the wireframe's earlier, pre-color-system turn used. `--rz-*`
tokens are aliased onto `--vlg-*` (`--rz-primary` → `--vlg-moss`, `--rz-danger` → `--vlg-clay`, etc.) rather
than hardcoded, so future palette or dark-mode changes stay a one-file edit. The signed-in strip specifically
uses `--vlg-pine`, which `styles.css` documents for exactly that role ("dark panels, staff/admin chrome,
section headers") — the wireframe's own 1e/1f mockups render that strip in an undocumented one-off tan that
matches no token and wasn't carried into the later revision; treated as a stale pre-color-system placeholder,
not a deliberate deviation. Typography stays Radzen's stock `material` scale — the token system doesn't define
one, and this ticket doesn't need to invent one to match it.

A second, unrelated Design project (**"Website main page wireframe"**, `ec317c69-...`) surfaced during
planning holds only the earlier, pre-color-system wireframe turn and doesn't appear in `list_projects` (i.e.
it isn't a tracked design-system project) — it isn't authoritative and shouldn't be cited going forward.

## The shell must work under both static SSR and an interactive circuit — and it does not use `<RadzenComponents />`

The app renders 100% static SSR today (Interactive Server is registered but nothing opts in) and
`MainLayout` is shared with the `[ExcludeFromInteractiveRouting]` Account pages, which depend on the plain
`method="post"` + `[CascadingParameter] HttpContext` flow for cookie sign-in. That rules out any shell
component whose behavior is C#-driven open/close state — `RadzenProfileMenu` and `RadzenMenu` render
permanently collapsed and unopenable under SSR, and `RadzenButton`'s `@onclick` is silently inert. The shell
(`SiteHeader`/`SignedInContextStrip`/`SignOutForm`/`SiteFooter`) uses only components that render as plain
markup with no JS-interop-driven state: `RadzenCard`, `RadzenStack`, `RadzenRow`/`RadzenColumn`, `RadzenText`,
`RadzenLink`, and `RadzenAlert` with `AllowClose="false"`. Navigation and sign-out stay real `<a>`/`NavLink`
elements and a real `<form method="post">`, never Radzen's click-driven equivalents.

This isn't a temporary simplification to be "upgraded" later — it's permanent for the shell specifically,
because P2-9/P2-10 will add pages that *do* need an interactive circuit (a `RadzenDataGrid` with paging, a
`DialogService`-driven form) via `@rendermode InteractiveServer` on those pages, while `MainLayout` keeps
wrapping both kinds of page at once. `AddRadzenComponents()` registers `DialogService` et al. as services, but
we deliberately don't add a `<RadzenComponents />` host to `MainLayout` — doing so with `@rendermode` would
open a SignalR circuit on every page including `Account/Login`, and without one it's four inert empty divs.
**A future page that needs `DialogService` should declare its own `<RadzenComponents
@rendermode="InteractiveServer" />` next to its own `@rendermode` declaration** — an interactive island inside
the statically-rendered shell — rather than promoting the whole layout to interactive.

## Light/dark toggle is vanilla JS, not Blazor

`styles.css`'s `--vlg-*` tokens ship full light/dark pairs, applied via `[data-theme]`/`prefers-color-scheme`
(above). A manual toggle followed from that for free on the CSS side, but needs *something* to flip
`<html data-theme>` and remember the choice across visits — and per this ADR's static-SSR constraint, that
can't be a Blazor `@onclick`. `wwwroot/js/theme-toggle.js` is plain vanilla JS: a `click` listener on
`document` (not the button itself, so it survives Blazor's enhanced navigation replacing `<body>`) that
flips `data-theme` and writes `localStorage`. `App.razor`'s `<head>` has a small blocking inline script that
reads that same key before first paint, to avoid a flash of the wrong theme on load — the one place this
ADR's "no interactivity" shell still needed *some* JS, deliberately outside Blazor's rendering model rather
than bending it.

**`data-theme` doesn't survive Blazor's enhanced navigation on its own.** The server never renders it — it's
client-only state — and enhanced navigation replaces `<html>`'s attributes with whatever the fresh server
response contains, i.e. no `data-theme` at all, silently falling back to `prefers-color-scheme`.
`theme-toggle.js` re-applies the stored value from `localStorage` on every such navigation, not just the
first hard load the `<head>` script covers.

**The hook for "every such navigation" is `Blazor.addEventListener('enhancedload', ...)` — confirmed by
reading the shipped `blazor.web.js` directly, not assumed.** There is no `'blazor:enhancedload'` DOM
`CustomEvent` on `document`; Blazor dispatches its lifecycle events through its own `window.Blazor` object.
An earlier version of this code assumed the DOM-event form, which silently never fired — the bug it was
meant to fix stayed fully present, and the Playwright verification that "confirmed" the fix passed only
because it used `Page.GotoAsync` between steps, which forces a full reload in Playwright and bypasses
enhanced navigation entirely (the exact code path being tested). `window.Blazor` exists as soon as its own
`<script>` tag runs, but `.addEventListener` is only bound onto it partway through Blazor's own async start
sequence; `theme-toggle.js` runs `defer` and can execute before that completes, so registering the listener
retries briefly rather than assuming the method is already there.

## Considered options

- **Radzen Blazor Pro, for `material3`** — rejected: a paid subscription and a vendored theme CSS blob in
  `wwwroot/css/` are exactly what removing Bootstrap was trying to get away from.
- **MudBlazor / Microsoft FluentUI Blazor / Ant Design Blazor** — rejected in favor of Radzen for component
  breadth (DataGrid, Scheduler, Charts) closest to what the dashboard work needs.
- **`<RadzenComponents />` in `MainLayout`, globally interactive** — rejected: forces a SignalR circuit onto
  every page, including the static-SSR Account sign-in flow, for a capability most pages don't use.

## Consequences

- Any new shell-level chrome (nav, header, footer) must be checked against the static-SSR constraint before
  reaching for a Radzen component with click-driven state — it's easy to reach for `RadzenMenu` or
  `RadzenProfileMenu` since they look like the obvious fit, and both are silently broken here.
- P2-9/P2-10 pages that need `DialogService` add their own
  `<RadzenComponents @rendermode="InteractiveServer" />`, scoped to themselves, not to the shared layout.
- `styles.css` has no `--vlg-on-pine` contrast token; `SignedInContextStrip.razor.css` overrides Radzen's own
  `.rz-button.rz-base.rz-shade-default` color with `!important` for this reason — verified visually (a real
  Playwright screenshot, not just a build) that `--vlg-on-primary` reads correctly against `--vlg-pine` in
  both themes before shipping.
- The design project is a live, user-owned artifact and can change after this ADR is written — re-read
  `styles.css` via `DesignSync` before trusting a token value quoted elsewhere (including this ADR) verbatim.

## Amendment (P2-26, #241)

The shell is one top bar. `SignedInContextStrip` is gone: its email and role moved into an account menu, and its
Dashboard button became a link in the bar. Menus are native `<details>`, which open without a circuit, dressed
in Radzen's button classes; `wwwroot/js/menus.js` closes them on an outside click or Escape. On a guide the bar
shows that guide's Tabs instead of the management links (ADR-0080). Where the text above names
`SignedInContextStrip` or its styling, this amendment supersedes it.

## Amendment (P2-24, #226)

The first alias block covered the hue and text tokens but not Radzen's neutral scale (`--rz-base-*`,
`--rz-on-base*`), so stripes, hovers and Light fills kept their light-theme greys under near-white text.

- The neutral scale is aliased onto the `--vlg-*` surfaces and ink, once, so it flips with the theme. The light
  theme takes the design system's warm greys in place of Radzen's neutral ones.
- `--rz-info*` is aliased onto `--vlg-dusk`, `--rz-secondary*` onto `--vlg-campfire`, and
  `--rz-on-info/-secondary/-success/-warning/-danger` onto `--vlg-on-primary`. Radzen's white text was unreadable
  on the lighter dark-theme hues, as was the pink of its focused grid cells.
- `app.css` overrides Radzen selectors, not tokens, in one place at this amendment (a second came with P14-2,
  #243, below): the outlined and text variants of the Light
  style. Radzen uses `--rz-base-200` there as a text colour, and no single value works as both that and a fill.
- Two new token pairs: `--vlg-ink-strong` for the top of the neutral scale, and `--vlg-scrim` for the dialog
  backdrop, which has to darken the page in both themes.

`ThemeContrastScenarios` and the Placement Undo scenario (E2E) measure contrast in the browser, so a Radzen
upgrade that undoes this shows up.

## Amendment (P14-2, #243)

Dialogs opened right of centre in a wide window. Radzen's `.rz-dialog-wrapper` is `position: fixed` and full
width, but sets no inline inset (its mask sets `inset-inline-start: 0`; the wrapper doesn't). A fixed element with
no inset keeps its static position, and this ADR has each page declare its own `<RadzenComponents />`, which
renders inside the centred `.vlg-main` column. So the wrapper started at that column's edge, and the dialog sat
`(viewport - column) / 2` right of centre, while the scrim covered the whole window.

`app.css` now overrides a second Radzen selector: `.rz-dialog-wrapper { inset-inline-start: 0; }`. It is global
because Radzen renders the wrapper itself, so a scoped rule would need a `::deep` wrapper on every hosting page.
Moving `<RadzenComponents />` into `MainLayout` stays rejected (a circuit on every page). E2E scenarios that open
a dialog at 1920x1080 check it is centred, so a Radzen upgrade that changes the wrapper shows up.
