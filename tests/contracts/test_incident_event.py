import json
import unittest
from pathlib import Path

from jsonschema import Draft202012Validator

ROOT = Path(__file__).resolve().parents[2]
SCHEMA_PATH = ROOT / "contracts" / "events" / "incident-submitted.v1.schema.json"
EXAMPLE_PATH = ROOT / "contracts" / "events" / "incident-submitted.v1.example.json"
VALIDATED_SCHEMA_PATH = ROOT / "contracts" / "events" / "incident-validated.v1.schema.json"


class IncidentEventContractTests(unittest.TestCase):
    def test_all_event_schemas_are_valid_json_schema(self) -> None:
        for path in (ROOT / "contracts" / "events").glob("*.schema.json"):
            with self.subTest(schema=path.name):
                schema = json.loads(path.read_text(encoding="utf-8"))
                Draft202012Validator.check_schema(schema)

    def test_published_fixture_matches_versioned_schema(self) -> None:
        for fixture_path in (ROOT / "contracts" / "events").glob("*.example.json"):
            schema_path = fixture_path.with_name(fixture_path.name.replace(".example.json", ".schema.json"))
            schema = json.loads(schema_path.read_text(encoding="utf-8"))
            event = json.loads(fixture_path.read_text(encoding="utf-8"))

            with self.subTest(fixture=fixture_path.name):
                errors = list(
                    Draft202012Validator(
                        schema, format_checker=Draft202012Validator.FORMAT_CHECKER
                    ).iter_errors(event)
                )
                self.assertEqual(errors, [])

    def test_schema_rejects_unknown_severity(self) -> None:
        schema = json.loads(SCHEMA_PATH.read_text(encoding="utf-8"))
        event = json.loads(EXAMPLE_PATH.read_text(encoding="utf-8"))
        event["payload"]["severity"] = "urgent"

        errors = list(Draft202012Validator(schema).iter_errors(event))
        self.assertTrue(any(error.path[-1] == "severity" for error in errors))

    def test_processed_event_contract_uses_distinct_versioned_type(self) -> None:
        schema = json.loads(VALIDATED_SCHEMA_PATH.read_text(encoding="utf-8"))
        self.assertEqual(schema["properties"]["eventType"]["const"], "incident.validated")
        self.assertEqual(schema["properties"]["schemaVersion"]["const"], 1)


if __name__ == "__main__":
    unittest.main()
