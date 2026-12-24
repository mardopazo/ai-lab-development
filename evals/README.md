# Evals

Measure the quality of `CatalogSearch` instead of judging it by feel.

## Dataset

`dataset.jsonl`: one JSON object per line.

| Field | Meaning |
|---|---|
| `id` | Stable identifier |
| `query` | Natural-language user query |
| `previous` | Earlier questions of the same chat, for follow-ups. Only the reply to `query` is graded |
| `expect.must_call` | Tools the model is expected to call |
| `expect.constraints` | Conditions for every product shown, and the filters the search must use |
| `expect.products` | The exact products to show, when only one set is right |
| `expect.behavior` | `ask_clarifying_question`, `decline_out_of_scope` or `report_no_results` |
| `expect.answer_pattern` | Regular expression that the answer must match, such as "sold out" |

The 20 queries cover filters, cheapest and most expensive, sold-out sizes, no results, vague and out-of-scope questions, a follow-up, an attempt to override the instructions, and five questions in Spanish. A unit test checks the expected results against the catalog.

## Grading

- **Code-based grading:** checks the tools called, the products shown, the filters of the search and, where it matters, the text. When a query lists the exact products, any search that finds them is accepted. Free text and stock filters are not compared.
- **Model-based grading (optional):** rate the clarity of the final answer.

## Running

```bash
dotnet run --project evals/AiLab.Evals -- --Chat:Provider=Claude
```

- This calls the Claude API and is billed. It reads the key from `.env`, like `CatalogSearch`.
- `--Evals:Runs=5` repeats every query, since a model does not always answer the same. The cost grows with it.
- It prints a results table and the failed replies. `--Evals:ShowAnswers=true` prints all of them. The exit code is 1 if any query fails.
- With `--Chat:Provider=Simulated` it costs nothing, but the simulated model only handles simple queries. In CI, the unit tests run the first four with it.

## Results

`claude-haiku-5-5` (default) on 2026-12-24, without prompt caching. The check is the one described below:

| Version | Runs of the 20 queries | Passed | Input tokens per run | Output tokens per run | Approximate cost per run |
|---|---|---|---|---|---|
| Without the check | 1 | 19 of 20 | 75,465 | 5,566 | US$ 0.01 |
| With the check | 2 | 38 of 40 | 79,629 | 5,352 | US$ 0.01 |

Prices per million tokens, input and output: US$ 0.10 and 0.50. `claude-opus-5-6` has not been run on the 20 queries. It passed the first four in one run, for about US$ 0.08.

### Prompt caching

The table above is from before caching. We compared three versions of the requests on the same day, with `claude-haiku-5-5`:

| Cached | 20 queries, twice | Saved | 4 chats of 4 questions, 4 times | Saved |
|---|---|---|---|---|
| Nothing | US$ 0.021 | | US$ 0.047 | |
| Instructions and tools | US$ 0.011 | 48% | US$ 0.032 | 31% |
| Those and the conversation (used) | US$ 0.011 | 48% | US$ 0.019 | 60% |

Tokens of the version in use, against no caching:

| Test | Version | Full price input | Cache write | Cache read | Output |
|---|---|---|---|---|---|
| 20 queries, twice | Nothing cached | 159,587 | 0 | 0 | 10,942 |
| | In use | 244 | 32,439 | 127,498 | 11,377 |
| 4 chats, 4 times | Nothing cached | 381,756 | 0 | 0 | 17,811 |
| | In use | 364 | 49,892 | 323,757 | 18,632 |

- Prices per million tokens: input US$ 0.10, cache write US$ 0.125, cache read US$ 0.01, output US$ 0.50.
- Caching does not change the output, which is now over half of the cost of the 20 queries.
- The cache lasts 5 minutes after its last use. A single question after a quiet period saves less, because it writes the cache first.
- The 20 queries passed 40 of 40 without caching and 39 of 40 with it. The failure was q009, described below.

### Answers without searching

Sometimes the model says "I searched for waterproof jackets" without calling any tool, so the customer sees no products. An instruction that forbids it made no visible difference (2 of 80 replies, against 1 of 80 without it).

Now the model also states the kind of its answer, and `ChatService` compares it with what happened. An answer that presents products needs a product, and one that says nothing matches needs a search. Otherwise the model is asked to search, once. We repeated five search queries 24 times each:

| Replies | Passed | Sent back to search | Passed after that |
|---|---|---|---|
| 120 | 119 | 2 | 2 |

The check trusts the kind that the model states, so a wrong kind can still get through. The failure was an incomplete answer, which the customer sees as an error.

### Known problem: more products than asked for

Asked for the cheapest jacket (q009), the model often adds the next cheapest ones. It passed 13 of 20 times, both with and without the check.

### Strict tool schemas with Haiku

We asked `claude-haiku-5-5` for a waterproof product with a maximum price and a size, 24 times with `strict` on the tools and 24 without it.

| Tool schemas | Passed | Searches with the price and the size | Input tokens |
|---|---|---|---|
| `strict: true` | 23 of 24 | 0 of 33 | 199,392 |
| `strict: false` | 24 of 24 | 27 of 27 | 107,764 |

With `strict`, the model often repeated the same incomplete search. The grader of that time did not notice, because it only checked the products shown. The tools are therefore not strict, and `CatalogTools` rejects invalid input.
