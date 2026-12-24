# CatalogSearch

Search over a fictional product catalog, through a chat page and an HTTP API. The chat uses a simulated model; connecting it to Claude is the next step.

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
| `POST` | `/api/chat` | Ask a question: `message`, and `conversationId` to continue a chat |
| `GET` | `/api/chat/model` | Which model is answering |

Filters of `/api/products`: `text`, `category`, `color`, `size`, `minPrice`, `maxPrice` (both inclusive), `waterproof`, `inStockOnly`, `limit` (1 to 50, default 20).

- `text` needs every word to match, comparing from the start of each word: `shoe` finds `shoes`.
- Results are sorted by price. `totalMatches` counts every match, even those left out by `limit`.
- With `size` and `inStockOnly=true`, only units of that size count.
- An unknown category or color returns 400 with the list of valid values, instead of an empty result.
- Stock of an unknown product or size returns 404.

## Data

200 invented products in [`data/catalog.json`](../../data). `Catalog:Provider` in `appsettings.json` chooses where they are searched:

| Provider | How it works |
|---|---|
| `Json` (default) | Loads the file in memory and filters with LINQ |
| `Sqlite` | Filters with SQL on a SQLite file, created from the JSON the first time |

To switch without editing the file, set an environment variable before starting:

```bash
Catalog__Provider=Sqlite dotnet run --project src/CatalogSearch
```

```powershell
$env:Catalog__Provider = "Sqlite"; dotnet run --project src/CatalogSearch
```

- The startup log says which provider is in use. An unknown value stops the startup.
- `Catalog:SqlitePath` is relative to the project folder, so the default is `src/CatalogSearch/data/catalog.db`. Git ignores it.
- An existing database is not updated when `catalog.json` changes. Delete the `.db` file to create it again.
- Both providers implement `IProductCatalog` and run the same tests, so they return the same results.

## Chat

Open `http://localhost:5300` for a messaging-style chat. Below it, each question adds a table with the products found and the tool calls that found them.

- A question becomes tool calls (`search_products`, `check_stock`), whose results go back to the model until it answers.
- The model answers with a text and product IDs. An ID that no tool returned in that chat is dropped, and the table is filled from the catalog, so it cannot show an invented product. The text itself is not checked.
- An invalid tool call goes back to the model as an error it can correct. After 6 rounds without an answer, the question fails.
- Chats are kept in server memory for 30 idle minutes, with up to 20 questions each.

**The model is simulated for now** (`Chat:Provider` = `Simulated`). It recognizes a fixed list of English and Spanish words, reads each question on its own, and needs no credentials. The Claude provider is the next step and implements the same `IChatModel` interface.

## Settings in `.env`

Copy `.env.example` to `.env` in the repository root. The app reads it at startup, and git ignores it.

- Real environment variables win over `.env`, and `.env` wins over `appsettings.json`.
- Any setting works, with `__` between levels: `Catalog__Provider=Sqlite`.
- The values stay inside this app; they are not added to the process environment.

## Planned

- Claude as the model, then Amazon Bedrock behind the same interface.
- Prompt caching for the static instructions and the catalog schema.
- Quality measured with the eval suite in [`/evals`](../../evals). The unit tests already run its sample queries against the simulated model.

## Status

Milestone 2 in progress. See [docs/roadmap.md](../../docs/roadmap.md).
