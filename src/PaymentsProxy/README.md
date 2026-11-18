# PaymentsProxy

A REST API in front of `LegacySoapSim`. Clients talk JSON; the proxy talks SOAP.

## Responsibilities

- Translate REST/JSON to SOAP/XML and back.
- Business rules: amount limits, duplicate detection, expiry.
- Log every request and response with sensitive fields masked.
- Verify payment status on demand and with a background check.

## Planned endpoints

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/payments` | Create a payment request |
| `GET` | `/payments/{code}` | Get status (verifies against the SOAP service) |
| `DELETE` | `/payments/{code}` | Cancel a pending request |

## Status
Not implemented yet. See [docs/roadmap.md](../../docs/roadmap.md), Milestone 4.
