# CLAUDE.md

Guidance for Claude Code when working in this repository.

## What this project is

`ai-lab-development` is a public lab that shows how to add AI to a legacy-style integration stack with .NET 10 and Claude. It contains a fake SOAP service, a REST proxy over it, an AI-powered catalog search, and an MCP server, in development, that will expose both as tools.

## Hard rules

1. **Fictional data only.** Never add real names, real endpoints, real company or agency systems, or real data structures from any employer or client. If unsure, invent it.
2. **No secrets in git.** API keys and connection strings go in environment variables. `.env` is git-ignored; only `.env.example` is committed.
3. **Never log secrets or full prompts containing personal data.**
4. Do not push or publish anything without being asked.

## Layout

- `src/LegacySoapSim`: fake SOAP payment service
- `src/PaymentsProxy`: REST proxy over the SOAP service (business rules, logging, verification)
- `src/CatalogSearch`: natural-language search with the Claude API (tool use, prompt caching)
- `src/McpServer`: MCP server that will expose proxy and catalog tools (in development)
- `evals/`: query dataset and grading code
- `data/`: fictional catalog data
- `tests/`: unit and integration tests
- `.claude/skills/`: project skills (dotnet-refactor-lab, test-generator, doc-writer, pr-description)
- `.claude/agents/`: project subagents (data-policy-reviewer)

## Commands

```bash
dotnet build
dotnet test
./scripts/bootstrap.sh     # or bootstrap.ps1 on Windows: only to generate the solution from zero
```

## Conventions

- C# on .NET 10, nullable reference types on, file-scoped namespaces.
- Small, focused commits with imperative messages.
- Every new feature comes with tests. Every change to prompts or tools comes with an eval run.
- Keep `docs/architecture.md` in sync with structural changes.
- Prefer verifying package names and versions against NuGet before adding a dependency.
- Before every commit or pull request, delegate to the `data-policy-reviewer` subagent, passing the output of `git diff --name-only main...HEAD`, and fix every BLOCK finding.
