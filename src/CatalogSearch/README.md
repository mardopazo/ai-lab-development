# CatalogSearch

Natural-language search over a fictional product catalog, using Claude with tool use.

Example: *"waterproof jacket under 80 dollars, size M, in stock"* is turned into tool calls (`search_products`, `check_stock`) instead of being answered from the model's memory.

## Design notes

- The model never invents products: answers come from tool results.
- Static instructions and the catalog schema use prompt caching.
- Quality is measured with the eval suite in [`/evals`](../../evals).
- The model is accessed through a provider interface so the Anthropic API and Amazon Bedrock can be swapped by configuration (see `.env.example`).

## Configuration

Environment variables only: `ANTHROPIC_API_KEY`, `CATALOG_SEARCH_MODEL`. Never commit values.

## Status
Not implemented yet. See [docs/roadmap.md](../../docs/roadmap.md), Milestones 2 and 3.
