# Data policy

- Every dataset in this repository is **fictional**: product names, prices, stock, payment identifiers, people and organizations are invented.
- The repository does not contain, and must never contain, data, schemas, endpoints, credentials or code taken from any employer, client or real system.
- Identifiers that look like real ones (tax IDs, card numbers, account numbers) must be obviously fake and must not pass real validation.
- Secrets are supplied through environment variables. `.env` is git-ignored.
- Before publishing a change, run a secret scan (`gitleaks detect`) and review the diff for anything that could identify a real system.

## Automated review

The project subagent `data-policy-reviewer` (`.claude/agents/data-policy-reviewer.md`) checks changed files against this policy before every commit or pull request. It is read-only and complements, but does not replace, the CI secret scan and a human review of the diff.

Terms that must never appear in the repository are kept in `.claude/denylist.local.txt`, which is git-ignored. Use `.claude/denylist.example.txt` as the template.
