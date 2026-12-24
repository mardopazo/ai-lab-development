# PaymentsProxy

A REST API in front of `LegacySoapSim`. Clients talk JSON; the proxy talks SOAP.

## Run

Start both services, each in its own terminal:

```bash
dotnet run --project src/LegacySoapSim
dotnet run --project src/PaymentsProxy
```

The API listens on `http://localhost:5200`. There are ready-made requests in [`PaymentsProxy.http`](PaymentsProxy.http).

## Endpoints

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/payments` | Create a payment request. Needs an `Idempotency-Key` header |
| `GET` | `/payments/{code}` | Read the status from the SOAP service |
| `DELETE` | `/payments/{code}` | Cancel a pending payment |

```http
POST http://localhost:5200/payments
Idempotency-Key: demo-1
Content-Type: application/json

{ "customerRef": "CUST-DEMO-001", "amount": 1500.50, "currency": "ARS", "description": "Demo order" }
```

## Errors

Errors are problem details (RFC 9457) with a stable `code`:

| HTTP | `code` | Cause |
|---|---|---|
| 400 | `invalid_amount`, `invalid_currency`, `missing_field` | Legacy codes `01`, `04`, `05` |
| 400 | `idempotency_key_required` | No key, or longer than 200 characters |
| 404 | `payment_not_found` | Legacy code `02` |
| 409 | `payment_not_cancellable` | Legacy code `03` |
| 409 | `duplicate_payment` | An equal payment is still pending. `existingCode` has its code |
| 422 | `idempotency_key_reused` | The key was used with other data |
| 422 | `amount_over_limit` | The amount is over the limit of its currency |
| 502 | `legacy_unavailable` | The SOAP service cannot be reached |
| 502 | `legacy_bad_reply` | SOAP Fault, cut connection or a reply that makes no sense |
| 504 | `legacy_timeout` | No reply in time |

A body that is not valid JSON also returns 400, without a `code`.

## Repeating a creation

The caller chooses one key per payment and repeats the same key when it retries.

- The first request returns 201. Repeating it with the same data returns 200 and the same payment as it was when created. Use `GET` for its current status.
- If the first request is still running, the repeated one waits for its result.
- A request that failed or was rejected is not remembered, so its key can be used again.
- Keys are kept in memory for 24 hours. A restart forgets them, and then repeating a request creates another payment.
- `LegacySoapSim` starts numbering again when it restarts, so restart both services together.

The proxy never retries a creation on its own. After a timeout or a cut connection it cannot know whether the payment was created, because the SOAP service can only be asked by code. Repeating the request may leave an extra payment there. Nobody has its code, so nobody can pay it, and it expires. This is safe only because creating a payment does not charge anything.

Reading is retried once. Cancelling is not: if the first call did cancel, the second one would say that it cannot be cancelled.

## Business rules

- **Largest amount:** ARS 1,000,000, USD 1,000 and EUR 1,000 for each payment. A larger one is rejected without calling the SOAP service. A currency without a configured limit has none.
- **Duplicates:** a payment for the same customer, amount and currency under another key is rejected while the first one is pending. The proxy asks the SOAP service for the current status, so once the first is paid, cancelled or expired, an equal one is allowed. Equal requests that arrive together go one at a time.

The proxy only knows the payments it created since it started, so a restart also forgets the duplicates.

## Logs

Every request and response is logged with its status, time, payment code and error code. The trace ID in brackets is part of the `traceId` of the error responses.

The customer reference is masked (`****01`). The description and the idempotency key are never logged. Neither is a path that is not one of this API, since it could hold anything.

## Configuration

| Key | Environment variable | Default |
|---|---|---|
| `PaymentsProxy:LegacySoapUrl` | `LEGACY_SOAP_URL` | `http://localhost:5100/soap` |
| `PaymentsProxy:LegacyTimeout` | `PaymentsProxy__LegacyTimeout` | `00:00:10` |
| `PaymentsProxy:IdempotencyRetention` | `PaymentsProxy__IdempotencyRetention` | `1.00:00:00` (24 hours) |
| `PaymentsProxy:MaxAmounts:ARS` (or another currency) | `PaymentsProxy__MaxAmounts__ARS` | See [Business rules](#business-rules) |

An invalid or unknown value in the `PaymentsProxy` section stops the startup.

These are real environment variables: this project does not read `.env`.

## SOAP client

It uses `System.ServiceModel.Http` with its own copy of the contract and no reference to the `LegacySoapSim` project, as with a system of someone else.

## Planned

- Background check of pending payments.

## Status

Milestone 3 in progress. See [docs/roadmap.md](../../docs/roadmap.md).
