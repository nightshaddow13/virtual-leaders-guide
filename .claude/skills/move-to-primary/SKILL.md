---
name: move-to-primary
description: Merge origin/main into a worktree's branch, push it, remove the worktree, and check the branch out in the primary checkout. Use when the user says "merge in main and move the code to the primary working folder" or similar.
---

Run the script from inside the worktree, in PowerShell (not Git Bash):

```powershell
& "<primary checkout>\.claude\skills\move-to-primary\move-to-primary.ps1"
```

It merges `origin/main`, pushes, removes the worktree and checks the branch out in the primary checkout, stopping at the first
problem (a merge conflict, uncommitted changes in the worktree, a failed push, or uncommitted changes in the primary that clash with
the branch). Pass `-SkipMerge` to skip the merge. Don't re-do its steps by hand; read its output and report it.

- It does not run tests. If the merge brought in changes, run the affected suites afterwards (`docs/agents/testing.md`).
- Stop this worktree's AppHost, and close shells or tools sitting in the worktree, before running it, or `git worktree remove` fails.
  Only stop processes you started.
- The primary's uncommitted changes are carried across the checkout, never discarded. If the checkout refuses, tell the user which
  files clash instead of forcing it.
- On a conflict the script stops with the worktree mid-merge: use the `resolving-merge-conflicts` skill, then run the script again
  with `-SkipMerge`.
