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

One run with the 4 sample queries on 2026-12-24. It is a first check that everything works together, too small to compare models.

| Model | Passed | Input tokens | Output tokens | Approximate cost |
|---|---|---|---|---|
| `claude-opus-5-6` | 4 of 4 | 15,269 | 1,142 | US$ 0.08 |

Tokens without prompt caching. Cost at US$ 4 per million input tokens and US$ 20 per million output tokens.
