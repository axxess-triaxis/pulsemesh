from fastapi import FastAPI
from pydantic import BaseModel, Field

app = FastAPI(
    title="PulseMesh AI Triage",
    version="0.1.0",
    description="Advisory-only triage boundary; no action is executed by this service.",
)


class TriageRequest(BaseModel):
    incident_id: str = Field(min_length=1, max_length=64)
    tenant_id: str = Field(min_length=1, max_length=128)
    severity: str = Field(pattern="^(low|medium|high|critical)$")


class TriageResponse(BaseModel):
    status: str
    recommendation: str | None
    evidence: list[str]
    requires_human_approval: bool
    model: str
    latency_ms: int
    estimated_cost_usd: float


@app.get("/health")
def health() -> dict[str, str]:
    return {"status": "ok"}


@app.post("/v1/triage", response_model=TriageResponse)
def triage(_request: TriageRequest) -> TriageResponse:
    # No tenant-scoped retrieval/model provider is wired yet, so refuse to
    # manufacture an incident-specific recommendation.
    return TriageResponse(
        status="insufficient_evidence",
        recommendation=None,
        evidence=[],
        requires_human_approval=True,
        model="none",
        latency_ms=0,
        estimated_cost_usd=0.0,
    )
