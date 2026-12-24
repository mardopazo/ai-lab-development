# Data

`catalog.json`: the fictional catalog used by `CatalogSearch`. 200 products in 8 categories, one product per line.

| Field | Meaning |
|---|---|
| `id` | Category prefix and number, for example `JKT-001` |
| `name`, `description` | Invented text, no real brands |
| `category`, `color` | Fixed lists of values |
| `price` | US dollars |
| `waterproof` | `true` or `false` |
| `stock` | Units per size. Products without sizes use `one-size` |

This file is the source of the data. The optional SQLite database of `CatalogSearch` is created from it.

Every product, price, size and stock level is invented. See [docs/data-policy.md](../docs/data-policy.md).
