# PulseMesh production deployment roadmap

This roadmap assumes AWS as the first production target and keeps deployments
infrastructure-as-code driven. No AWS account, region, domain, budget, identity
provider, or credentials have been supplied, so this document does not provision
cloud resources or claim a cost estimate.

## Recommended target

Use ECS on Fargate for the API, WebSocket gateway, stream processor, AI service,
and static control-room container. This avoids operating a Kubernetes control
plane while retaining the existing container boundaries. Keep the Helm chart
as an option for teams that already operate Kubernetes.

A separate development environment on AKS, for Kubernetes practice with
synthetic data, is defined in `infra/terraform/environments/aks-dev` and
described in `docs/KUBERNETES_RUNBOOK.md`. It does not change this production
target or meet the gates below.

- Route public HTTPS through CloudFront and AWS WAF to an Application Load
  Balancer. Route `/api/*` to the .NET API, `/ws` to the Go gateway, and `/` to
  the control room. Use ACM certificates and Route 53 only after a domain is
  selected.
- Run ECS tasks in private subnets with no public IPs. Separate task execution
  roles from application task roles, scope permissions per service, and inject
  secrets from Secrets Manager. Use ECR for immutable image artifacts and
  GitHub Actions OIDC rather than long-lived AWS access keys.
- Start with RDS for PostgreSQL, ElastiCache for Redis, and Amazon MSK for the
  Kafka-compatible event backbone. Keep data services private, encrypted, and
  backed up; test restore procedures before production.
- For the Apache analytics path, add Managed Service for Apache Flink for
  streaming, S3 with Glue Data Catalog and Iceberg for durable analytics, and
  EMR Serverless for Spark. Add MWAA only when there are production DAGs that
  justify its operational cost. Keep the existing local Kafka/Flink/Spark/
  Airflow profile for development.
- Use Cognito or the organization's existing OIDC provider for user identity.
  Derive tenant identity from verified claims, enforce RBAC and tenant isolation
  at every API/data boundary, and record auditable approval and access events.
- Export structured logs, traces, and metrics to CloudWatch through
  OpenTelemetry. Define actionable alarms from the SLOs before enabling
  production traffic.

## Delivery sequence and gates

### 0. Make the local stack production-shaped

- Build immutable, multi-stage images; run as non-root; provide health checks
  and graceful shutdown behavior.
- Keep browser traffic same-origin through `/api` and `/ws` routes, and keep
  local published ports bound to loopback.
- Prove submit, persistence, outbox delivery, gateway fan-out, processor
  validation, and UI display with a Docker-based acceptance test.
- Pin base images and dependencies, generate an SBOM, scan images, and require
  CI to build every deployable image.

### 1. Close product security gaps before staging

- Select an OIDC provider and implement frontend login/token lifecycle. The API
  now has a provider-neutral JWT validation path for non-development, but it
  still needs a real issuer/audience configuration and end-to-end auth tests.
- Map the verified subject and tenant claims to users and roles; enforce RBAC
  and authorization tests.
- Remove the development tenant selector from non-development deployments.
- Add tenant-isolation coverage across PostgreSQL, Redis, broker topics, search,
  exports, and WebSocket subscriptions.
- Add migrations, append-only audit events, retention policy, rate limiting,
  request limits, security headers, and secret rotation procedures.

### 2. Establish an AWS non-production environment

- Decide AWS account ownership, region/data residency, domain, availability
  target, recovery objectives, expected traffic, and monthly budget.
- Create VPC/subnets, security groups, ECS cluster, ECR repositories, ALB,
  CloudFront/WAF, KMS keys, Secrets Manager entries, logs, alarms, and
  GitHub Actions OIDC roles with Terraform.
- Deploy isolated development and staging environments. Do not copy real
  incident or customer data into development.
- Evaluate cost and availability options for RDS, ElastiCache, and MSK before
  creating paid managed services.

### 3. Deploy the application and event backbone

- Publish versioned images by commit SHA; deploy staging via GitHub Actions
  using OIDC and task execution roles.
- Route API and WebSocket traffic through the ALB; use health checks,
  deployment circuit breakers, gradual rollout, and rollback on alarms.
- Provision Kafka topics, ACLs, retention, schema compatibility rules, dead
  letter/quarantine consumers, and replay procedures as code.
- Exercise database migrations and outbox recovery against staging dependencies.

### 4. Enable Apache analytics and AI safely

- Add Flink jobs, Iceberg tables, Spark jobs, Glue Catalog policy, and Airflow
  DAGs only after event schemas, tenant filtering, retention, and data ownership
  are reviewed.
- Keep AI advisory-only until retrieval is tenant-scoped, evidence is returned,
  model evaluations pass, budgets/latency are measured, and human approvals are
  authenticated and audited.

### 5. Production release and operations

- Complete threat-model review, penetration testing, load tests, SLO baselines,
  dashboards, alerts, on-call runbooks, incident response, and restore/DR
  rehearsals.
- Verify encryption, least privilege, vulnerability handling, data deletion,
  tenant isolation, dependency/image provenance, and secret rotation.
- Obtain explicit product, security, and budget approval; release to a small
  tenant cohort, observe error budgets, then expand gradually.

## Current blockers and next action

The largest release blockers are the frontend OIDC login, RBAC, production
tenant isolation, managed dependency provisioning, container/image validation,
and measured operational SLOs. AWS account/region/domain/budget and
identity-provider choices are also needed before any paid resource can be
created.

The Angular production artifact now uses same-origin API/WebSocket paths, and
the API has a fail-closed JWT/tenant-claim gate outside Development. Next, select
an OIDC provider, implement browser login and RBAC, then complete Docker-based
acceptance coverage and tenant-isolation tests before creating a staging
environment.

The repository is not uploaded to external migration or analysis services as
part of this plan. No production credentials or real customer data are stored
in this repository.
