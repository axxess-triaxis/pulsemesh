"""Contract tests for the versioned domain models in contracts/models/."""

import copy
import json
import unittest
from pathlib import Path

from jsonschema import Draft202012Validator

ROOT = Path(__file__).resolve().parents[2]
MODELS = ROOT / "contracts" / "models"


def load(name: str) -> dict:
    return json.loads((MODELS / name).read_text(encoding="utf-8"))


def errors(schema: dict, document: dict) -> list:
    validator = Draft202012Validator(schema, format_checker=Draft202012Validator.FORMAT_CHECKER)
    return list(validator.iter_errors(document))


class DomainModelSchemaTests(unittest.TestCase):
    def test_expected_models_exist(self) -> None:
        for name in ("assignment.v1", "field-report.v1"):
            with self.subTest(model=name):
                self.assertTrue((MODELS / f"{name}.schema.json").is_file())
                self.assertTrue((MODELS / f"{name}.example.json").is_file())

    def test_every_model_schema_is_valid_and_its_example_matches(self) -> None:
        schemas = sorted(MODELS.glob("*.schema.json"))
        self.assertTrue(schemas, "contracts/models has no schemas")
        for schema_path in schemas:
            with self.subTest(schema=schema_path.name):
                schema = json.loads(schema_path.read_text(encoding="utf-8"))
                Draft202012Validator.check_schema(schema)
                example_path = schema_path.with_name(schema_path.name.replace(".schema.json", ".example.json"))
                self.assertTrue(example_path.is_file(), f"{example_path.name} is missing")
                example = json.loads(example_path.read_text(encoding="utf-8"))
                self.assertEqual(errors(schema, example), [])

    def test_format_checker_enforces_date_time(self) -> None:
        # jsonschema registers date-time only when rfc3339-validator is installed;
        # without it every timestamp string passes silently.
        self.assertIn("date-time", Draft202012Validator.FORMAT_CHECKER.checkers)

    def test_malformed_timestamps_are_rejected(self) -> None:
        cases = (
            ("assignment.v1", "assignedAt"),
            ("field-report.v1", "observedAt"),
            ("field-report.v1", "receivedAt"),
        )
        for model, field in cases:
            for value in ("yesterday", "2026-01-15 10:30", "2026-13-40T99:00:00Z"):
                with self.subTest(model=model, field=field, value=value):
                    document = load(f"{model}.example.json")
                    document[field] = value
                    self.assertTrue(errors(load(f"{model}.schema.json"), document))

    def test_models_declare_a_versioned_id_and_reject_unknown_fields(self) -> None:
        for schema_path in sorted(MODELS.glob("*.schema.json")):
            with self.subTest(schema=schema_path.name):
                schema = json.loads(schema_path.read_text(encoding="utf-8"))
                self.assertTrue(schema["$id"].endswith(f"/contracts/models/{schema_path.name}"))
                self.assertEqual(schema["properties"]["schemaVersion"]["const"], 1)
                self.assertFalse(schema["additionalProperties"])


class AssignmentModelTests(unittest.TestCase):
    def setUp(self) -> None:
        self.schema = load("assignment.v1.schema.json")
        self.example = load("assignment.v1.example.json")

    def test_active_example_has_no_release_time(self) -> None:
        self.assertEqual(self.example["status"], "active")
        self.assertNotIn("releasedAt", self.example)

    def test_rejects_unknown_role(self) -> None:
        assignment = copy.deepcopy(self.example)
        assignment["role"] = "owner"
        self.assertTrue(errors(self.schema, assignment))

    def test_rejects_unknown_assignee_type(self) -> None:
        assignment = copy.deepcopy(self.example)
        assignment["assignee"]["type"] = "bot"
        self.assertTrue(errors(self.schema, assignment))

    def test_released_assignment_requires_release_time(self) -> None:
        assignment = copy.deepcopy(self.example)
        assignment["status"] = "released"
        self.assertTrue(errors(self.schema, assignment))
        assignment["releasedAt"] = "2026-01-15T11:00:00Z"
        self.assertEqual(errors(self.schema, assignment), [])

    def test_active_assignment_cannot_have_release_time(self) -> None:
        assignment = copy.deepcopy(self.example)
        assignment["releasedAt"] = "2026-01-15T11:00:00Z"
        self.assertTrue(errors(self.schema, assignment))

    def test_rejects_empty_or_oversized_tenant(self) -> None:
        for tenant in ("", "t" * 129):
            with self.subTest(length=len(tenant)):
                assignment = copy.deepcopy(self.example)
                assignment["tenantId"] = tenant
                self.assertTrue(errors(self.schema, assignment))

    def test_rejects_non_uuid_incident_id(self) -> None:
        assignment = copy.deepcopy(self.example)
        assignment["incidentId"] = "incident-1"
        self.assertTrue(errors(self.schema, assignment))


class FieldReportModelTests(unittest.TestCase):
    def setUp(self) -> None:
        self.schema = load("field-report.v1.schema.json")
        self.example = load("field-report.v1.example.json")

    def test_report_may_exist_before_an_incident(self) -> None:
        report = copy.deepcopy(self.example)
        report.pop("incidentId", None)
        self.assertEqual(errors(self.schema, report), [])

    def test_rejects_unknown_severity_estimate(self) -> None:
        report = copy.deepcopy(self.example)
        report["severityEstimate"] = "urgent"
        self.assertTrue(errors(self.schema, report))

    def test_rejects_oversized_summary_and_details(self) -> None:
        for field, length in (("summary", 161), ("details", 10001)):
            with self.subTest(field=field):
                report = copy.deepcopy(self.example)
                report[field] = "x" * length
                self.assertTrue(errors(self.schema, report))

    def test_rejects_out_of_range_coordinates(self) -> None:
        for field, value in (("latitude", 90.5), ("latitude", -91), ("longitude", 180.5), ("longitude", -181)):
            with self.subTest(field=field, value=value):
                report = copy.deepcopy(self.example)
                report["location"][field] = value
                self.assertTrue(errors(self.schema, report))

    def test_location_needs_coordinates_together(self) -> None:
        report = copy.deepcopy(self.example)
        del report["location"]["longitude"]
        self.assertTrue(errors(self.schema, report))

    def test_location_may_be_a_description_only(self) -> None:
        report = copy.deepcopy(self.example)
        report["location"] = {"description": "North loading dock (synthetic)"}
        self.assertEqual(errors(self.schema, report), [])

    def test_rejects_unknown_fields(self) -> None:
        report = copy.deepcopy(self.example)
        report["reporterEmail"] = "someone@example.com"
        self.assertTrue(errors(self.schema, report))


if __name__ == "__main__":
    unittest.main()
