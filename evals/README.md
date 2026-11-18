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

- **Code-based grading:** check tool calls and that every returned product satisfies the constraints.
- **Model-based grading (optional):** rate the clarity of the final answer.

## Running

Not implemented yet. Runs that call a model are on demand; CI uses a recorded or mocked mode.

## Results

A results table (per model and provider) will be added here.
