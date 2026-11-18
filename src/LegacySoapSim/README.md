# LegacySoapSim

A fake SOAP payment service that behaves like a legacy system: verbose XML, coarse error codes, in-memory state. All data is fictional.

## Planned operations

| Operation | Purpose |
|---|---|
| `CreatePaymentRequest` | Create a payment request for a fictional customer and amount; returns a request code |
| `GetPaymentStatus` | Return the status of a request: `PENDING`, `PAID`, `EXPIRED`, `CANCELLED` |
| `CancelPaymentRequest` | Cancel a pending request |

## Run

```bash
dotnet run --project src/LegacySoapSim
```

Listens on `http://localhost:5100/soap` (see `.env.example`).

## Status
Not implemented yet. See [docs/roadmap.md](../../docs/roadmap.md), Milestone 1.
