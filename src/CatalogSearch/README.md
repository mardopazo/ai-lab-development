# CatalogSearch

Search over a fictional product catalog, through a chat page and an HTTP API. The chat can use Claude or a simulated model that costs nothing.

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
- The model also states the kind of its answer. If it presents products or says that nothing matches without a search or product behind it, the answer is not shown and the model is asked to search. If it does it again, the customer sees an error.
- An invalid tool call goes back to the model as an error it can correct. After 6 rounds without an answer, the question fails.
- Chats are kept in server memory for 30 idle minutes, with up to 20 questions of 500 characters each.

### Models

`Chat:Provider` chooses who answers. The page and the startup log show which one is in use.

| Provider | How it works |
|---|---|
| `Simulated` (default) | Recognizes a fixed list of English and Spanish words and reads each question on its own. No AI, credentials or cost |
| `Claude` | Calls the Claude API. Every question is billed and sent to Anthropic, along with the chat so far |

To use Claude, set these in `.env`:

```
Chat__Provider=Claude
ANTHROPIC_API_KEY=your key
```

- Without a key, the SDK uses an `ant auth login` session if there is one.
- `CATALOG_SEARCH_MODEL` changes the model. The default is `claude-haiku-5-5`. For harder questions, `claude-opus-5-6` is more capable and costs far more; it requires 30-day data retention by Anthropic.
- If a safety classifier declines a request, the API retries it with another Claude model, except with Haiku, which has no fallback.
- Prompt caching is on: the instructions, the tools and the chat so far are read from a cache that lasts 5 minutes. In our tests it cut the cost of a chat by 60%. See [`/evals`](../../evals).
- The log has the tokens of each question, but never the question, the answer or the key.

## Settings in `.env`

Copy `.env.example` to `.env` in the repository root. This app and the evals read it at startup, and git ignores it.

- Real environment variables win over `.env`, and `.env` wins over `appsettings.json`.
- Any setting works, with `__` between levels: `Catalog__Provider=Sqlite`.
- The values stay inside this app; they are not added to the process environment.

## Planned

- Amazon Bedrock as another provider.

## Status

Milestone 2 complete. See [docs/roadmap.md](../../docs/roadmap.md).
