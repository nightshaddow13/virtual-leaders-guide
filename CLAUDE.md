## Agent skills

### Issue tracker

Issues are tracked in GitHub Issues for nightshaddow13/virtual-leaders-guide. See `docs/agents/issue-tracker.md`.

### Story scoping

New stories must be vertical slices (UI to DB, or DB to UI) — no API-only or other single-layer stories.
Applies to new stories only, not the existing backlog. See `docs/agents/story-scoping.md`.

### Triage labels

Default label vocabulary (needs-triage, needs-info, ready-for-agent, ready-for-human, wontfix). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout (CONTEXT.md + docs/adr/ at repo root). See `docs/agents/domain.md`.

### Coding standards

XML doc comment (`///`) conventions, including the interface/`<inheritdoc/>` rule, and where design rationale
belongs now that bare `//` comments don't survive. Also covers Blazor components: the 40-line threshold for
requiring a `.razor.cs` code-behind, component-scoped `.razor.css` over global CSS, and bUnit for component
tests. See `docs/agents/coding-standards.md` (also at `CODING_STANDARDS.md` for tools that look there).

### Running tests

PowerShell (not Git Bash), and stop this checkout's dev AppHost before E2E. See `docs/agents/testing.md`.

### Code search

Prefer `codebase-memory-mcp` over `Grep`/`Glob` for finding code definitions, implementations, and call chains. See `docs/agents/code-search.md`.

### Wireframes

Stories that add or visibly change UI need a wireframe before planning starts — prompt the user for one if it's
missing. Doesn't apply to test-only, backend-only, or infra stories. Wireframes and design tokens live in
two Claude artifacts, read via the `Artifact` tool (not `WebFetch` or `DesignSync`). See
`docs/agents/wireframes.md`.

### Pull requests

Every PR that visibly changes the UI includes screenshots (both themes where relevant, before and after) in
its description, captured while testing in Chrome and hosted on the `pr-screenshots` branch. Other PRs say
"No visible change." PRs are opened through the story-planning skill's closing steps, not `/ship`. See `docs/agents/pull-requests.md`.

### Story planning

Two-pass planning for a `P#-##` backlog ticket: resolve the issue, gather docs/wireframe/code, write a
first-pass plan, then grill it into a second pass. Triggered by "lets plan for P2-3" or similar. See
`.agents/skills/plan-story/SKILL.md`.
