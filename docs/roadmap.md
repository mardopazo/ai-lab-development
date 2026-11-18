# Roadmap

Status legend: [ ] planned, [~] in progress, [x] done

## Milestone 1: Foundation
- [ ] Solution and projects generated (`scripts/bootstrap`)
- [ ] CI: build, test, secret scan
- [ ] `LegacySoapSim` with three operations
- [ ] Project skills in `.claude/skills`

## Milestone 2: AI catalog search
- [ ] Fictional catalog dataset (about 200 products)
- [ ] First end-to-end natural-language query
- [ ] Tool use: `search_products`, `check_stock`, filters
- [ ] Prompt caching
- [ ] Eval dataset (about 20 queries) and graded results in the README

## Milestone 3: Provider abstraction
- [ ] Model provider interface in `CatalogSearch`
- [ ] Anthropic API provider
- [ ] Amazon Bedrock provider
- [ ] Same eval suite run on both providers

## Milestone 4: Payments proxy and MCP
- [ ] `PaymentsProxy`: REST over SOAP, business rules, masked logging
- [ ] `McpServer` exposing proxy and catalog tools
- [ ] Integration tests across components
- [ ] Short demo recording

## Milestone 5: v1.0
- [ ] Final architecture diagram
- [ ] Documentation pass
- [ ] Tag `v1.0`
