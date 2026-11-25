---
name: pr-description
description: Writes pull request descriptions for this repository. Use when creating a PR, writing a PR, or when the user asks to summarize the changes of a branch for a pull request.
---

# PR description

1. Run `git log main..HEAD --oneline` and `git diff main...HEAD` to see everything on this branch. Use the repository's default branch if it is not `main`.
2. Write the description in this format:

## What
One sentence explaining what this PR does.

## Why
Brief context on why the change is needed. Link it to a milestone in `docs/roadmap.md` when it applies.

## Changes
- Bullet points of specific changes, grouped by component (`src/LegacySoapSim`, `src/PaymentsProxy`, ...).
- Mention any files deleted or renamed.

## How it was tested
- Tests added or changed, and the commands run (for example `dotnet test`).
- Manual checks, if any.
- For changes to prompts or tools: eval results before and after.

## Checklist
- [ ] No real data, endpoints or names (see `docs/data-policy.md`)
- [ ] No secrets in the diff
- [ ] Docs updated if the structure changed (`README.md`, `docs/architecture.md`, `docs/roadmap.md`)

## Rules

- Describe what the diff shows, not what was intended. If something is unclear or untested, say so.
- Never invent test results. If tests were not run, write that.
- Keep it short and concrete. No marketing language.
