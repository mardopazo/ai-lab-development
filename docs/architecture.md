# Architecture

## Goal

Show a realistic path for adding AI capabilities to an environment where the systems of record are legacy (SOAP services, stored-procedure style logic) and the new pieces are modern (REST, LLMs, MCP).

## Components

```mermaid
flowchart LR
    subgraph Clients
      A[AI assistant via MCP]
      B[Browser / HTTP client]
    end
    A -.-> M[McpServer, planned]
    B --> C[CatalogSearch]
    B --> P[PaymentsProxy]
    M -.-> C
    M -.-> P
    P --> S[LegacySoapSim<br/>fake SOAP service]
    C --> L[(Claude API)]
    C --> D[(Fictional catalog data)]
```

### LegacySoapSim
A fake SOAP service for payment requests (SoapCore, `XmlSerializer`), listening on `http://localhost:5100/soap` with the WSDL at `?wsdl`. Operations: `CreatePaymentRequest`, `GetPaymentStatus`, `CancelPaymentRequest`. State is in memory. It intentionally behaves like a legacy system: verbose XML, coarse numeric result codes in the body with HTTP 200, and `PENDING` orders that expire after a configurable time. A non-SOAP `POST /admin/pay/{code}` hook, on by default only in Development, marks orders as paid so the proxy can be tested end to end. Details in [src/LegacySoapSim/README.md](../src/LegacySoapSim/README.md).

### PaymentsProxy
Wraps the SOAP service behind a clean REST API on `http://localhost:5200`. It creates, reads and cancels payments, and turns numeric codes and connection failures into HTTP errors with a stable `code`. Creating is idempotent through an `Idempotency-Key` header, kept in memory. The proxy has its own copy of the SOAP contract and does not reference the `LegacySoapSim` project.

- Callers authenticate with a JWT, which the proxy validates but does not issue. Scopes separate reading from writing, and each client only reaches the payments it created.
- Business rules: a configurable largest amount per currency, and no second payment from the same client with the same customer, amount and currency while the first is pending.
- Every request and response is logged, with the customer reference masked and free text left out.
- A background service asks the SOAP service about the pending payments and logs the ones that were paid, expired or cancelled.

### CatalogSearch
Web application on `http://localhost:5300`. It serves a chat page and exposes a filtered search and a stock check over HTTP, backed by `IProductCatalog`. There are two implementations, chosen by the `Catalog:Provider` setting: in memory from `data/catalog.json` (default), or a SQLite database created from that file.

The page has a messaging-style chat and a table with the results of each query. `ChatService` runs the tool-use loop: the model calls `search_products` and `check_stock` instead of guessing, and only products returned by a tool can be shown. An answer that claims results without a search behind it is sent back to the model. The model sits behind `IChatModel`; the `Chat:Provider` setting chooses Claude or a simulated model that needs no credentials (default). Quality is measured by the eval suite in `evals/`, which runs the same `ChatService`.

Requests to Claude use prompt caching for the instructions, the tools and the conversation.

### McpServer
Planned. It will expose selected capabilities of the proxy and the catalog as MCP tools and resources so any MCP-compatible assistant can use them.

## Cross-cutting concerns

- **Configuration:** `appsettings.json` in each project, overridden by environment variables. `CatalogSearch` and the evals also read `.env`; see `.env.example`.
- **Security:** no secrets in the repo; masked logs; fictional data; JWT authentication in `PaymentsProxy`.
- **Quality:** unit and end-to-end tests run in CI and never call a real model. The evals call one, so they run on demand.
- **Provider abstraction:** `CatalogSearch` talks to the model through `IChatModel`, so the provider is chosen by configuration: simulated or the Anthropic API today, Amazon Bedrock planned.

## Decisions

Architecture decisions are recorded in [docs/decisions](decisions/).
