# Domain models

Versioned JSON Schemas for PulseMesh domain records. Event envelopes live in
`../events/`. These schemas describe the records themselves, so services in
any language validate the same shape.

| Model | Schema | Notes |
|---|---|---|
| Assignment | `assignment.v1.schema.json` | A user or team assigned to one incident with a role (`incident_commander`, `responder`, `observer`). `status` is `active` or `released`; `releasedAt` is required when released and forbidden while active. |
| Field report | `field-report.v1.schema.json` | An observation from the field. `incidentId` is optional because a report can arrive before triage links it to an incident. `location` holds latitude and longitude together, a description, or both. |

The incident model is defined by the API (`services/api/IncidentDbContext.cs`)
and the `incident-submitted.v1` event payload.

Rules:

- People are referenced only by opaque identity-provider subjects (`assignee.id`,
  `assignedBy`, `reportedBy`), never by name or email.
- Every record carries `tenantId` (1 to 128 characters) and `schemaVersion`.
- Unknown fields are rejected. Changing a field's meaning, or removing or
  renaming a field, needs a new version file; follow the compatibility policy in
  `../events/README.md`.
- Examples are synthetic and safe to publish.

`tests/contracts/test_domain_models.py` checks each schema, validates each
example, and rejects the invalid cases listed above.

The API stores and serves assignments (`services/api/Assignments.cs`), and
`services/api.tests/AssignmentTests.cs` checks its JSON against
`assignment.v1.schema.json`. Field reports are a contract only; no service
stores them yet.
