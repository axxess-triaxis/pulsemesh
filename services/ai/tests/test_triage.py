import json
from pathlib import Path

from fastapi.testclient import TestClient

from services.ai.app.main import app

client = TestClient(app)


def test_triage_does_not_invent_recommendations_without_evidence() -> None:
    fixture_path = Path(__file__).parents[1] / "eval" / "fixtures" / "insufficient-evidence.json"
    fixture = json.loads(fixture_path.read_text(encoding="utf-8"))
    response = client.post("/v1/triage", json=fixture["request"])

    assert response.status_code == 200
    result = response.json()
    for field, expected in fixture["expected"].items():
        assert result[field] == expected
    assert result["estimated_cost_usd"] == 0
