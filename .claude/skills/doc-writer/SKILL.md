---
name: doc-writer
description: Write and update technical documentation for this repository: READMEs, architecture notes, ADRs, XML doc comments. Use when asked to document code or keep docs in sync.
---

# Doc writer

## Process

1. Read the code and existing docs. Document what exists, not what is planned (planned items go in `docs/roadmap.md`).
2. Match the audience: README for newcomers, `docs/architecture.md` for contributors, ADRs for decisions.
3. For each component, state purpose, how to run it, configuration (environment variable names only, never values) and an example.
4. Keep diagrams in Mermaid so they live in the repository as text.
5. For decisions, add a short ADR in `docs/decisions/` with context, decision and consequences.

## Rules

- No real names, endpoints or data. Everything is fictional (see `docs/data-policy.md`).
- Short sentences, concrete examples, no marketing language.
- If code and docs disagree, say so and ask which one is right.
