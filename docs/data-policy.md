# Data policy

- Every dataset in this repository is **fictional**: product names, prices, stock, payment identifiers, people and organizations are invented.
- The repository does not contain, and must never contain, data, schemas, endpoints, credentials or code taken from any employer, client or real system.
- Identifiers that look like real ones (tax IDs, card numbers, account numbers) must be obviously fake and must not pass real validation.
- Secrets are supplied through environment variables. `.env` is git-ignored.
- Before publishing a change, run a secret scan (`gitleaks detect`) and review the diff for anything that could identify a real system.
