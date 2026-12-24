# PaymentsProxy

A REST API in front of `LegacySoapSim`. Clients talk JSON; the proxy talks SOAP.

## Run

Start both services, each in its own terminal:

```bash
dotnet run --project src/LegacySoapSim
dotnet run --project src/PaymentsProxy
```

The API listens on `http://localhost:5200`. Every request needs a token, see [Authentication](#authentication). There are ready-made requests in [`PaymentsProxy.http`](PaymentsProxy.http). In Visual Studio, the launch profile **Payments (SOAP + proxy)** starts both services.

## Authentication

The proxy accepts signed JWTs in the `Authorization: Bearer` header. It only validates them. In a real system an identity server issues them; here `dotnet user-jwts` does, for development only:

```bash
dotnet user-jwts create --project src/PaymentsProxy --name demo --scope payments:read --scope payments:write
```

Restart the proxy after creating the first token, so it loads the signing key. The key is kept in the .NET user secrets, outside the repository, and is only read in the Development environment. The tokens last three months; `--valid-for 1h` makes a shorter one. Do not commit tokens.

- **Client:** the `sub` claim (`--name`) identifies the client. Use an identifier of an application, never of a person, because it is written in the log. Use a single issuer, since equal `sub` values count as the same client. Each client only sees and cancels the payments it created. For any other the answer is 404, the same as for a code that does not exist.
- **Scopes:** `payments:read` to read, `payments:write` to create and cancel.
- **Other environments:** set the issuer, audience and keys (or `Authority`) under `Authentication:Schemes:Bearer`. Without them every token is rejected. There is no setting to turn the authentication off.

The proxy keeps in memory who created each payment. After a restart it returns 404 for the earlier ones, even if the SOAP service still has them.

The SOAP service has no authentication. Whoever reaches it directly skips the proxy, so a real one must not be exposed.

## Endpoints

| Method | Path | Scope | Purpose |
|---|---|---|---|
| `POST` | `/payments` | `payments:write` | Create a payment request. Needs an `Idempotency-Key` header |
| `GET` | `/payments/{code}` | `payments:read` | Read the status from the SOAP service |
| `DELETE` | `/payments/{code}` | `payments:write` | Cancel a pending payment |

```http
POST http://localhost:5200/payments
Authorization: Bearer {{token}}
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
| 401 | `unauthorized` | No token, or it is expired, altered or from another issuer |
| 403 | `forbidden` | The token does not have the scope |
| 404 | `payment_not_found` | Legacy code `02`, or the payment of another client |
| 409 | `payment_not_cancellable` | Legacy code `03` |
| 409 | `duplicate_payment` | An equal payment is still pending. `existingCode` has its code |
| 422 | `idempotency_key_reused` | The key was used with other data |
| 422 | `amount_over_limit` | The amount is over the limit of its currency |
| 502 | `legacy_unavailable` | The SOAP service cannot be reached |
| 502 | `legacy_bad_reply` | SOAP Fault, cut connection or a reply that makes no sense |
| 504 | `legacy_timeout` | No reply in time |

A body that is not valid JSON also returns 400, without a `code`.

## Repeating a creation

The keys of each client are separate. The caller chooses one key per payment and repeats the same key when it retries.

- The first request returns 201. Repeating it with the same data returns 200 and the same payment as it was when created. Use `GET` for its current status.
- If the first request is still running, the repeated one waits for its result.
- A request that failed or was rejected is not remembered, so its key can be used again.
- Keys are kept in memory for 24 hours. A restart forgets them, and then repeating a request creates another payment.
- `LegacySoapSim` starts numbering again when it restarts, so restart both services together. Otherwise a new payment can take a code that the proxy remembers as belonging to another client.

The proxy never retries a creation on its own. After a timeout or a cut connection it cannot know whether the payment was created, because the SOAP service can only be asked by code. Repeating the request may leave an extra payment there. Nobody has its code, so nobody can pay it, and it expires. This is safe only because creating a payment does not charge anything.

Reading is retried once. Cancelling is not: if the first call did cancel, the second one would say that it cannot be cancelled.

## Business rules

- **Largest amount:** ARS 1,000,000, USD 1,000 and EUR 1,000 for each payment. A larger one is rejected without calling the SOAP service. A currency without a configured limit has none.
- **Duplicates:** a payment from the same client for the same customer, amount and currency under another key is rejected while the first one is pending. The proxy asks the SOAP service for the current status, so once the first is paid, cancelled or expired, an equal one is allowed. Equal requests that arrive together go one at a time.

The proxy only knows the payments it created since it started, so a restart also forgets the duplicates.

## Background check

The SOAP service cannot notify anybody, so every 30 seconds the proxy asks it about the pending payments it created. When one is paid, expired or cancelled, it logs the change and stops checking that payment:

```
Payment PR00000001 is now PAID
```

If the SOAP service is down, it logs a warning and tries again in the next round. Payments cancelled through the proxy are not checked. The list is kept in memory, so a restart forgets it.

## Logs

Every request and response is logged with its status, time, client, payment code and error code. The trace ID in brackets is part of the `traceId` of the error responses.

The customer reference is masked (`****01`). The token, the description and the idempotency key are never logged. A client that is not a plain identifier, such as an email, is shown as `(hidden)`. A path that is not one of this API is not written either, since it could hold anything.

## Configuration

| Key | Environment variable | Default |
|---|---|---|
| `PaymentsProxy:LegacySoapUrl` | `LEGACY_SOAP_URL` | `http://localhost:5100/soap` |
| `PaymentsProxy:LegacyTimeout` | `PaymentsProxy__LegacyTimeout` | `00:00:10` |
| `PaymentsProxy:IdempotencyRetention` | `PaymentsProxy__IdempotencyRetention` | `1.00:00:00` (24 hours) |
| `PaymentsProxy:PendingCheckInterval` | `PaymentsProxy__PendingCheckInterval` | `00:00:30` |
| `PaymentsProxy:MaxAmounts:ARS` (or another currency) | `PaymentsProxy__MaxAmounts__ARS` | See [Business rules](#business-rules) |

An invalid or unknown value in the `PaymentsProxy` section stops the startup.

These are real environment variables: this project does not read `.env`.

## SOAP client

It uses `System.ServiceModel.Http` with its own copy of the contract and no reference to the `LegacySoapSim` project, as with a system of someone else.

## Status

Complete. See [docs/roadmap.md](../../docs/roadmap.md).
