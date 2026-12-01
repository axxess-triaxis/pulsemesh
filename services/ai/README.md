# AI triage boundary

The FastAPI endpoint is intentionally fail-closed. Until tenant-filtered
retrieval and a reviewed model adapter are available, triage returns
`insufficient_evidence`, no recommendation, and requires human approval. It
does not execute actions or call an external model.

From the repository root, install focused test dependencies and run the AI tests:

```sh
python -m pip install -r services/ai/requirements-dev.txt
python -m pytest services/ai/tests
```
