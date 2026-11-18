# Tests

`scripts/bootstrap` generates the xUnit project `AiLab.Tests` here.

- Unit tests for business rules (proxy) and tool handlers (catalog).
- Integration tests across components using the fake SOAP service.
- Tests never call a real model API; use fakes for the model provider.
