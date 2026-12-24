# CatalogSearch

Search over a fictional product catalog. Today it is a filtered search over HTTP; the natural-language chat with Claude is the next step.

## Run

```bash
dotnet run --project src/CatalogSearch
```

Listens on `http://localhost:5300`. Ready-made requests are in [`CatalogSearch.http`](CatalogSearch.http).

## Endpoints

| Method | Path | Purpose |
|---|---|---|
| `GET` | `/api/products` | Search with optional filters, combined with AND |
| `GET` | `/api/products/{id}/stock?size=M` | Stock of one product in one size |

Filters of `/api/products`: `text`, `category`, `color`, `size`, `minPrice`, `maxPrice` (both inclusive), `waterproof`, `inStockOnly`, `limit` (1 to 50, default 20).

- `text` needs every word to match, comparing from the start of each word: `shoe` finds `shoes`.
- Results are sorted by price. `totalMatches` counts every match, even those left out by `limit`.
- With `size` and `inStockOnly=true`, only units of that size count.
- An unknown category or color returns 400 with the list of valid values, instead of an empty result.
- Stock of an unknown product or size returns 404.

## Data

200 invented products in [`data/catalog.json`](../../data), loaded in memory at startup. The search code depends on `IProductCatalog`, so the storage can change without touching it.

## Planned: natural-language chat

- A web page with a messaging-style chat. Below it, a table shows the products found by each query.
- Example: *"waterproof jacket under 80 dollars, size M, in stock"* becomes tool calls (`search_products`, `check_stock`) instead of being answered from the model's memory.
- The model never invents products: every product shown must come from a tool result.
- Static instructions and the catalog schema use prompt caching.
- Quality is measured with the eval suite in [`/evals`](../../evals).
- The model is accessed through a provider interface so the Anthropic API and Amazon Bedrock can be swapped by configuration (see `.env.example`).

## Status

Milestone 2 in progress. See [docs/roadmap.md](../../docs/roadmap.md).
