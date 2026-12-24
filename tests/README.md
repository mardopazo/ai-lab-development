# Tests

```bash
dotnet test
```

One xUnit project, `AiLab.Tests`, with a folder for each component:

| Folder | What it covers |
|---|---|
| `LegacySoapSim/` | Business rules, expiry and the SOAP endpoint, with raw envelopes |
| `PaymentsProxy/` | Authentication, idempotency, business rules, errors, logs and the background check, against a fake SOAP client. `EndToEndTests` uses the real `LegacySoapSim` |
| `CatalogSearch/` | Search on both catalog providers, the chat and its tools, and the requests to Claude |
| `Evals/` | The grader, and the expected results of the dataset against the catalog |

- No test calls a real model or needs a key, even if `.env` has one.
- Time is simulated where it matters (expiry, idempotency keys), so nothing waits for real minutes.
- To measure the answers of a real model, see [evals](../evals/README.md).
