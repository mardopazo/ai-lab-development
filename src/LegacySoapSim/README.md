# LegacySoapSim

A fake SOAP payment service that behaves like a legacy system: verbose XML, coarse numeric result codes, in-memory state. All data is fictional.

Built with [SoapCore](https://github.com/DigDes/SoapCore) 1.2.1.18 on .NET 10, using `XmlSerializer` (ASMX-style flat parameters, controlled element order).

## Run

```bash
dotnet run --project src/LegacySoapSim
```

- SOAP endpoint: `http://localhost:5100/soap`
- WSDL: `http://localhost:5100/soap?wsdl` (import it in SoapUI or Postman)
- Namespace / SOAPAction prefix: `urn:ailab:legacy:payments:v1/PaymentService/<Operation>`

Ready-made envelopes live in [`samples/`](samples/) and [`LegacySoapSim.http`](LegacySoapSim.http).

## Operations

| Operation | Input | Output |
|---|---|---|
| `CreatePaymentRequest` | `customerRef`, `amount`, `currency`, `description` | `OrderCode` (`PR` + 8 digits), `Status=PENDING`, `ExpiresAt` |
| `GetPaymentStatus` | `orderCode` | `Status`, `Amount`, `Currency`, `ExpiresAt` |
| `CancelPaymentRequest` | `orderCode` | `Status=CANCELLED` (only if `PENDING`) |

Every result starts with `ResultCode` and `ResultMessage`.

## Result codes

Business errors **always** return HTTP 200 with the code in the body, never a SOAP Fault:

| Code | Message | When |
|---|---|---|
| `00` | `OK` | Success |
| `01` | `MONTO INVALIDO` | Amount ≤ 0 or more than 2 decimals |
| `02` | `PEDIDO INEXISTENTE` | Unknown order code |
| `03` | `PEDIDO NO CANCELABLE` | Cancel on an order that is not `PENDING` |
| `04` | `MONEDA INVALIDA` | Currency other than `ARS`, `USD`, `EUR` (case-sensitive) |
| `05` | `DATO OBLIGATORIO FALTANTE` | Missing `customerRef` or `currency` |

Malformed XML or a value that cannot be parsed (e.g. `amount=abc`) produces a SOAP Fault, SoapCore's default.

The simulator does **not** apply amount limits or duplicate detection: those belong to `PaymentsProxy`.

## Expiry

A `PENDING` order becomes `EXPIRED` once `ExpiresAfter` has passed (evaluated lazily, on the next read or write). `PAID` and `CANCELLED` never expire.

## Admin hook (not SOAP)

`POST /admin/pay/{code}` marks a `PENDING` order as `PAID`. Returns 200, 404 (unknown) or 409 (not `PENDING`).
Enabled only when `LegacySoapSim:EnableAdmin=true` (on in `appsettings.Development.json`, off by default).
The startup log says whether it is `ENABLED` or `DISABLED`, and shows the configured expiry. It only accepts POST: a browser GET returns 405.

## Configuration

| Key | Env var | Default |
|---|---|---|
| `LegacySoapSim:ExpiresAfter` | `LegacySoapSim__ExpiresAfter` | `00:15:00` |
| `LegacySoapSim:EnableAdmin` | `LegacySoapSim__EnableAdmin` | `false` (`true` in Development) |

These are real environment variables: this project does not read `.env`. The orders are kept in memory, so a restart deletes them and the codes start again from `PR00000001`.

## SoapCore note

On `WebApplication`, `app.UseSoapEndpoint<T>(...)` does not compile (CS0121: ambiguous between the `IApplicationBuilder` and `IEndpointRouteBuilder` overloads). `Program.cs` casts to `IEndpointRouteBuilder` to pick the endpoint-routing one.
