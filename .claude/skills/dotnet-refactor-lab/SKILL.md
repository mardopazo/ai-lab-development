---
name: dotnet-refactor-lab
description: Refactor C# and VB.NET code safely. Use when asked to clean up, simplify, modernize or restructure .NET code without changing behavior.
---

# .NET refactor

Refactor in small, verifiable steps. Behavior must not change unless the user asks.

## Process

1. **Read first.** Understand what the code does and who calls it. Search for usages before renaming or moving anything.
2. **Pin behavior.** If there are no tests around the code, write characterization tests first (use the `test-generator` skill).
3. **One change at a time.** Extract method, rename, remove duplication, replace magic values, reduce nesting. Build and run tests after each step.
4. **Modernize carefully.** Prefer nullable reference types, file-scoped namespaces, pattern matching, `async`/`await` end to end, `HttpClientFactory`, dependency injection.
5. **Data access.** Parameterize every SQL command. Never build SQL by concatenating input.
6. **Report.** Summarize what changed, what was verified, and anything risky left alone.

## Rules

- Do not mix refactoring with feature work in the same commit.
- Keep public signatures stable unless the user approves a breaking change.
- Do not introduce new dependencies without saying so.
