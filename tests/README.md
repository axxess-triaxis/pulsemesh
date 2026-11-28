# Test structure

- `contracts/`: OpenAPI and JSON Schema compatibility tests; safe synthetic
  fixtures only.
- `unit/`: isolated domain and serialization tests per service.
- `integration/`: PostgreSQL, Redis, broker, and service-boundary tests. Run
  against disposable Compose dependencies.
- `e2e/`: browser-driven operator workflows using Playwright.
- `load/`: repeatable k6 scenarios; record environment, event shape, duration,
  concurrency, and pass/fail SLOs with every result.

The initial executable contract test is:

```sh
python -m pip install -r tests/contracts/requirements.txt
python -m unittest discover -s tests/contracts
```

End-to-end, broker integration, and load suites are intentionally separate from
the fast unit/contract gate so they can be run against the local stack.
