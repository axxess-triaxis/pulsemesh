# AI triage boundary

The FastAPI endpoint is intentionally fail-closed. Until tenant-filtered
retrieval and a reviewed model adapter are available, triage returns
`insufficient_evidence`, no recommendation, and requires human approval. It
does not execute actions or call an external model.

Run focused tests with `python -m pip install -r requirements-dev.txt` followed
by `python -m pytest tests`, from this directory.
