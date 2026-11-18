# ADR 0001: Single monorepo, .NET 8

- **Status:** accepted
- **Date:** 2026-11-18

## Context
The lab combines a fake legacy service, a proxy, an AI search component and an MCP server. They share data, configuration and tests, and are meant to be read together.

## Decision
Keep everything in one repository and one .NET 8 solution. Use C# across all components. Course exercises that use Python live outside the repository; only the .NET application of those ideas is committed.

## Consequences
- One place to clone, build, test and demo.
- Cross-component integration tests are straightforward.
- If the SDK support for a component is weak in C#, that component can be written in another language behind a clear interface; record it as a new ADR.
