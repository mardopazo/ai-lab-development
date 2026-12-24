# Roadmap

Status legend: [ ] planned, [~] in progress, [x] done

## Milestone 1: Foundation
- [x] Solution and projects generated (`scripts/bootstrap`)
- [x] CI: build, test, secret scan
- [x] `LegacySoapSim` with three operations
- [x] Project skills in `.claude/skills`

## Milestone 2: AI catalog search
- [x] Fictional catalog dataset (200 products) with filtered search and stock check
- [x] Catalog storage chosen by configuration: JSON in memory or SQLite
- [x] First end-to-end natural-language query
- [x] Web page: messaging-style chat with a results table per query
- [x] Tool use: `search_products`, `check_stock`, filters
- [x] Prompt caching
- [x] Eval dataset (20 queries) and graded results in `evals/README.md`

## Milestone 3: Payments proxy and MCP
- [x] `PaymentsProxy`: REST over SOAP, business rules, masked logging, JWT authentication and background check
- [ ] `McpServer` exposing proxy and catalog tools
- [~] Integration tests across components: proxy and SOAP service (done), `McpServer`
- [ ] Short demo recording

## Milestone 4: Provider abstraction
- [x] Model provider interface in `CatalogSearch`
- [x] Anthropic API provider
- [ ] Amazon Bedrock provider
- [ ] Same eval suite run on both providers

## Milestone 5: v1.0
- [ ] Final architecture diagram
- [ ] Documentation pass
- [ ] Tag `v1.0`
