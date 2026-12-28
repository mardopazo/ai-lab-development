# ai-lab-development

A hands-on lab for building **AI-enabled applications on top of a legacy-style integration stack**, using .NET 10 and Claude.

Everything here is generic and uses **fictional data**. The goal is to show reusable patterns, not any real system:

| Component | What it demonstrates |
|---|---|
| `src/LegacySoapSim` | A fake SOAP payment service, the kind of legacy endpoint you have to integrate with |
| `src/PaymentsProxy` | A REST API over the SOAP service: JWT authentication, idempotent creation, business rules, masked logs and a background check of pending payments |
| `src/CatalogSearch` | A chat page that finds products from questions in English or Spanish, with the Claude API or a simulated model: tool use, prompt caching, results checked by code |
| `src/McpServer` | **Planned.** An MCP server that will expose the proxy and the catalog as tools an AI assistant can call |
| `evals/` | A dataset of 20 queries, a grader and the results, so quality is measured and not guessed |
| `tests/` | Unit and end-to-end tests. None of them calls a real model |
| `.claude/` | Claude Code skills (.NET refactoring, tests, documentation, pull requests) and a subagent that looks for real data before publishing |

> **Status:** the payment services and the catalog chat work. The MCP server and Amazon Bedrock are next. See [docs/roadmap.md](docs/roadmap.md).

## What it looks like

![Catalog chat answering one question in English and one in Spanish, with a table of products for each](docs/images/catalog-chat.png)

The catalog chat with `claude-haiku-5-5`. The tables come from the catalog, not from the text of the model, and show the searches that the model asked for.

## Architecture

See [docs/architecture.md](docs/architecture.md).

```mermaid
flowchart LR
    B[Browser] --> CS[CatalogSearch]
    H[HTTP client] --> PP[PaymentsProxy]
    A[AI assistant] -.-> MCP[McpServer, planned]
    MCP -.-> CS
    MCP -.-> PP
    PP --> SOAP[LegacySoapSim]
    CS --> LLM[(Claude API)]
```

Dotted lines are not built yet.

## Quick start

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download), Git.

```bash
dotnet build
dotnet test
```

`scripts/bootstrap` generates the solution from zero. A clone already has it, so you do not need to run it.

No key is needed: the catalog chat starts with a simulated model. To use Claude, which bills every question, copy `.env.example` to `.env` and follow [src/CatalogSearch](src/CatalogSearch/README.md#models). Never commit `.env`.

### Visual Studio

Open `AiLab.slnx`, choose a launch profile in the list next to the **Start** button and press F5:

| Profile | Starts, in this order |
|---|---|
| All services | `LegacySoapSim`, `PaymentsProxy`, `CatalogSearch` |
| Payments (SOAP + proxy) | `LegacySoapSim`, `PaymentsProxy` |
| Catalog chat | `CatalogSearch` |

The profiles are in `AiLab.slnLaunch`. If they are not in the list, search for "multi launch" in **Tools > Options** and turn it on (Visual Studio 2022 17.11 or later).

### Command line

Run each one in its own terminal, in this order:

```bash
dotnet run --project src/LegacySoapSim    # http://localhost:5100/soap?wsdl
dotnet run --project src/PaymentsProxy    # http://localhost:5200/payments
dotnet run --project src/CatalogSearch    # http://localhost:5300
```

`PaymentsProxy` needs a token: see [src/PaymentsProxy](src/PaymentsProxy/README.md).

## Data and security

- All data in this repo is fictional. See [docs/data-policy.md](docs/data-policy.md).
- No secrets are stored in the repository. They go in environment variables, or in `.env` for `CatalogSearch`. Git ignores that file.
- CI runs a secret scan on every pull request and on every push to `main`.

## License

[MIT](LICENSE)
