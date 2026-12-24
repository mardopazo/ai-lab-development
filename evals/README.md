# Evals

Measure the quality of `CatalogSearch` instead of judging it by feel.

## Dataset

`dataset.sample.jsonl`: one JSON object per line.

| Field | Meaning |
|---|---|
| `id` | Stable identifier |
| `query` | Natural-language user query |
| `expect.must_call` | Tools the model is expected to call |
| `expect.constraints` | Constraints every returned product must satisfy |

The sample file has a few entries. The target is about 20 queries covering filters, ambiguity, no-result cases and out-of-scope questions.

## Grading

- **Code-based grading:** check tool calls and that every returned product satisfies the constraints. For behaviors, check that no products are shown, and that it asks a question or calls no tools.
- **Model-based grading (optional):** rate the clarity of the final answer.

## Running

```bash
dotnet run --project evals/AiLab.Evals -- --Chat:Provider=Claude
```

- This calls the Claude API and is billed. It reads the key from `.env`, like `CatalogSearch`.
- With `--Chat:Provider=Simulated` it runs without cost. The unit tests do the same in CI.
- It prints a table with the result, tools and tokens of each query, and then the answers. The exit code is 1 if any query fails.

## Results

The 4 sample queries on 2026-12-24, without prompt caching. This is a first check that everything works together, too small to compare the quality of the models.

| Model | Runs | Passed | Input tokens per run | Output tokens per run | Approximate cost per run |
|---|---|---|---|---|---|
| `claude-haiku-5-5` (default) | 3 | 12 of 12 | 12,870 | 1,307 | US$ 0.002 |
| `claude-opus-5-6` | 1 | 4 of 4 | 15,295 | 1,158 | US$ 0.08 |

Prices per million tokens, input and output: Haiku US$ 0.10 and 0.50, Opus US$ 4 and 20.

### Strict tool schemas with Haiku

We asked `claude-haiku-5-5` for a waterproof product with a maximum price and a size, 24 times with `strict` on the tools and 24 without it.

| Tool schemas | Passed | Searches with the price and the size | Input tokens |
|---|---|---|---|
| `strict: true` | 23 of 24 | 0 of 33 | 199,392 |
| `strict: false` | 24 of 24 | 27 of 27 | 107,764 |

With `strict`, the model often repeated the same incomplete search. The grader did not notice, because it checks the products shown and not the filters used. The tools are therefore not strict, and `CatalogTools` rejects invalid input.
