# Architecture

## Goal

Show a realistic path for adding AI capabilities to an environment where the systems of record are legacy (SOAP services, stored-procedure style logic) and the new pieces are modern (REST, LLMs, MCP).

## Components

```mermaid
flowchart LR
    subgraph Clients
      A[AI assistant via MCP]
      B[Console / HTTP client]
    end
    A --> M[McpServer]
    B --> C[CatalogSearch]
    B --> P[PaymentsProxy]
    M --> C
    M --> P
    P --> S[LegacySoapSim<br/>fake SOAP service]
    C --> L[(Claude API)]
    C --> D[(Fictional catalog data)]
```

### LegacySoapSim
A fake SOAP service for payment requests. Operations (planned): `CreatePaymentRequest`, `GetPaymentStatus`, `CancelPaymentRequest`. State is in memory. It intentionally behaves like a legacy system: verbose XML, coarse error codes.

### PaymentsProxy
Wraps the SOAP service behind a clean REST API. Responsibilities:
- Translate REST/JSON to SOAP/XML and back.
- Apply business rules (amount limits, duplicate detection, expiry).
- Log every request and response, with sensitive fields masked.
- Verify payment status on demand and through a background check.

### CatalogSearch
Natural-language search over a fictional product catalog. The model calls tools (`search_products`, `check_stock`, filters) instead of guessing. Uses prompt caching for the static catalog schema and instructions. Quality is measured by the eval suite.

### McpServer
Exposes selected capabilities of the proxy and the catalog as MCP tools and resources so any MCP-compatible assistant can use them.

## Cross-cutting concerns

- **Configuration:** environment variables, see `.env.example`.
- **Security:** no secrets in the repo; masked logs; fictional data.
- **Quality:** unit tests, integration tests and evals run in CI. Evals that call a model run on demand; CI uses a recorded/mocked mode.
- **Provider abstraction (planned):** `CatalogSearch` talks to the model through an interface so the provider (Anthropic API or Amazon Bedrock) can be swapped by configuration.

## Decisions

Architecture decisions are recorded in [docs/decisions](decisions/).
