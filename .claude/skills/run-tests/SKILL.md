---
name: run-tests
description: Run this repo's tests (unit, bUnit, AppHost, E2E) and diagnose a stack that won't start. Use before reporting work as done, when asked to run tests, before exploratory testing in the browser, or when E2E or AppHost tests fail to boot.
---

Read `docs/agents/testing.md` at the repo root and follow it.

For exploratory testing in Chrome, start the app with `.claude/skills/run-tests/start-exploratory-stack.ps1` (PowerShell) rather than by hand; `docs/agents/testing.md` says how it signs in and what data to make.
