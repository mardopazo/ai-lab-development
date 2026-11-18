# ai-lab-development

A hands-on lab for building **AI-enabled applications on top of a legacy-style integration stack**, using .NET 10 and Claude.

Everything here is generic and uses **fictional data**. The goal is to show reusable patterns, not any real system:

| Component | What it demonstrates |
|---|---|
| `src/LegacySoapSim` | A fake SOAP payment service, the kind of legacy endpoint you have to integrate with |
| `src/PaymentsProxy` | A REST proxy over the SOAP service: business rules, request/response logging, payment verification |
| `src/CatalogSearch` | Natural-language product search with the Claude API: tool use, prompt caching, measured with evals |
| `src/McpServer` | An MCP server that exposes the proxy and the catalog as tools an AI assistant can call |
| `.claude/skills` | Reusable Claude Code skills: .NET refactoring, test generation, documentation |
| `evals/` | A dataset of queries and graded results, so quality is measured and not guessed |

> **Status:** work in progress. See [docs/roadmap.md](docs/roadmap.md).

## Architecture

See [docs/architecture.md](docs/architecture.md).

```mermaid
flowchart LR
    U[User / AI assistant] --> MCP[McpServer]
    MCP --> CS[CatalogSearch]
    MCP --> PP[PaymentsProxy]
    PP --> SOAP[LegacySoapSim]
    CS --> LLM[(Claude API)]
```

## Quick start

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download), Git.

```powershell
# Windows (PowerShell)
./scripts/bootstrap.ps1
```

```bash
# macOS / Linux
./scripts/bootstrap.sh
```

The script creates the solution and projects, wires the references and runs the first build.

Then configure your environment:

```bash
cp .env.example .env   # add your own API key; never commit .env
```

## Data and security

- All data in this repo is fictional. See [docs/data-policy.md](docs/data-policy.md).
- No secrets are stored in the repository. Use environment variables.
- CI runs a secret scan on every push.

## License

[MIT](LICENSE)
