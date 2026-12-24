# McpServer

**Not implemented yet:** the project only has the initial template. It will be a Model Context Protocol server that exposes this lab's capabilities as tools any MCP-compatible assistant can call.

## Planned tools

| Tool | Backed by | Purpose |
|---|---|---|
| `search_catalog` | CatalogSearch | Natural-language product search |
| `create_payment_request` | PaymentsProxy | Create a payment request |
| `get_payment_status` | PaymentsProxy | Check the status of a request |

`PaymentsProxy` needs a JWT, so this server will need its own token to call it.

## Status

Planned. See [docs/roadmap.md](../../docs/roadmap.md), Milestone 3.
