---
name: test-generator
description: Generate unit and characterization tests for .NET code with xUnit. Use when asked to add tests, raise coverage, or pin existing behavior before a refactor.
---

# Test generator

## Process

1. Identify the unit under test and its collaborators. Prefer testing public behavior.
2. List scenarios: happy path, boundaries, invalid input, error handling, and any rule stated in the code or docs.
3. Write xUnit tests with clear names: `Method_Scenario_ExpectedResult`.
4. Use fakes or mocks only for external boundaries (HTTP, database, clock, model API). Never call a real model API from a unit test.
5. Run the tests. A new test should fail when the behavior it covers is broken: verify that by temporarily changing the code or reasoning about it explicitly.

## Characterization tests (legacy code)

When behavior is unclear, record what the code does today: call it with representative inputs and assert the observed outputs. Mark them clearly so they can be reviewed later.

## Rules

- Tests must be deterministic: no real time, randomness or network.
- Keep arrange/act/assert visible and short.
- Test data is fictional.
