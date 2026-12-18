# Pull requests: screenshots are part of the description

Every PR that visibly changes the UI carries screenshots in its description, so a reviewer can see the
change without checking out the branch. PRs are opened by the closing steps of the story-planning skill
(`.agents/skills/plan-story/SKILL.md`, step 8), not by `/ship`.

A PR with no visible change (backend-only, infra, test-only, docs) says so in one line instead:
"No visible change." Don't leave the section out.

## What to capture

Take them while exercising the change in Chrome (`docs/agents/testing.md`, exploratory testing), not
afterwards from memory.

- The screens the change touches, at a normal desktop width.
- **Both themes** (light and dark) when the change touches colour, layout or any component.
- Before and after, when the change alters an existing screen. Take "before" from `main` or from the issue.
- States the change adds or fixes: an open dialog, a focused control, an error, a disabled button.
- Test data only: throwaway Events and the E2E fixture accounts. Never a screenshot showing real people's
  names or emails.

Use the Chrome tool's `computer` screenshot action with `save_to_disk: true`, and name files for what they
show: `dashboard-dark-after.png`, not `ss_1.png`.

## Where they live

GitHub has no API for uploading images to a PR description, and committing them to the feature branch would
put binaries in `main` when it merges. So they go on a separate, never-merged branch, `pr-screenshots`:

```bash
git fetch origin pr-screenshots 2>/dev/null          # absent the first time
git worktree add ../vlg-screenshots pr-screenshots 2>/dev/null \
  || git worktree add --orphan -b pr-screenshots ../vlg-screenshots
mkdir -p ../vlg-screenshots/<pr-number-or-issue>
cp <saved files> ../vlg-screenshots/<pr-number-or-issue>/
git -C ../vlg-screenshots add . && git -C ../vlg-screenshots commit -m "Screenshots for #<n>"
git -C ../vlg-screenshots push -u origin pr-screenshots
git worktree remove ../vlg-screenshots
```

Reference them in the description with a `?raw=true` blob URL, which renders for anyone who can see the
repo, private included:

```markdown
![Dashboard, dark theme, after](https://github.com/nightshaddow13/virtual-leaders-guide/blob/pr-screenshots/226/dashboard-dark-after.png?raw=true)
```

Never put the images on the feature branch.

## When the PR is opened

The PR is opened as a **draft** as soon as the tests pass, so `/code-review` has somewhere to leave its
findings for the user to reply to (`.claude/skills/code-review/SKILL.md`, steps 6 and 7). The screenshots don't
exist yet at that point: the description's `## Screenshots` section says "Pending: added after the Chrome pass."
and is replaced, with `gh pr edit --body`, once they do. Mark the PR ready then.

## Description layout

Put a `## Screenshots` section after the summary: a short caption per image, light and dark side by side
where it fits. Remember the attribution line from the session's reminder goes at the very end.

When a PR is already open without screenshots, add them by editing the description (`gh pr edit --body`),
not in a comment.
