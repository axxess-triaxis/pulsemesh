# Terraform

| Path | What it is |
|---|---|
| `modules/metadata` | Shared names and tags. Creates nothing. |
| `environments/aks-dev` | One small AKS cluster, a container registry and a budget alert. **Costs money when applied.** |

Nothing here is applied by CI. The `kubernetes` workflow runs only `terraform
fmt` and `terraform validate`, with no cloud credentials. Deploying, stopping,
destroying and expected cost are in `docs/KUBERNETES_RUNBOOK.md`.

## Why AKS and not GKE

Both would run this chart. This is a development environment for practice, not
the production target: `docs/DEPLOYMENT_PLAN.md` still recommends AWS ECS.

| | AKS | GKE |
|---|---|---|
| Control plane | Free tier has no management fee (see the cost note in the runbook) | $0.10 per cluster-hour, offset by a monthly credit of $74.40 that covers one zonal or Autopilot cluster |
| Smallest system node | 4 vCPUs, no B series | Smaller shared-core nodes are allowed |
| NetworkPolicy | Built in (Cilium, chosen here) | Built in (Dataplane V2) |
| Identity and registry | Entra ID sign-in, managed identity pulls from the registry | Equivalent with Google IAM |

GKE can be cheaper at this size because it allows smaller nodes. AKS was chosen
because the team's other cloud work is on Azure, so one subscription, one
sign-in and one set of cost controls cover both. GKE figures come from Google's
pricing page as quoted by a web search on 2026-12-17; check them before relying
on them.

## Choices that limit cost and access

- The budget is scoped to the subscription and filtered to two resource groups.
  AKS puts the nodes in a second group, which a budget on the first would miss.
- A budget only sends email. `node_count_max` caps the node pool.
- Kubernetes API access is limited to the CIDR ranges you list, local accounts
  are disabled, and sign-in uses Entra ID.
- Nothing creates a public endpoint for the application.

## Remote state

State is kept in Azure Storage and never in git. It can contain sensitive
values. The storage account is created once by hand, because Terraform cannot
store its state in an account that it has not created yet:

```sh
az group create --name rg-pulsemesh-tfstate --location centralindia
az storage account create --name <unique-name> --resource-group rg-pulsemesh-tfstate \
  --sku Standard_LRS --min-tls-version TLS1_2 --allow-blob-public-access false \
  --allow-shared-key-access false
az storage account blob-service-properties update --account-name <unique-name> \
  --resource-group rg-pulsemesh-tfstate --enable-versioning true
az role assignment create --role "Storage Blob Data Contributor" \
  --assignee "$(az ad signed-in-user show --query id --output tsv)" \
  --scope "$(az storage account show --name <unique-name> --resource-group rg-pulsemesh-tfstate --query id --output tsv)"
az storage container create --name tfstate --account-name <unique-name> --auth-mode login
```

Then copy `backend.hcl.example` to `backend.hcl` and
`terraform.tfvars.example` to `terraform.tfvars`, and fill both in. Git ignores
the copies.

## Check without credentials

```sh
terraform fmt -check -recursive infra/terraform
terraform -chdir=infra/terraform/environments/aks-dev init -backend=false
terraform -chdir=infra/terraform/environments/aks-dev validate
```

`validate` checks the configuration against the provider's schema. It does not
check quotas, permissions, names already in use or prices; only `terraform plan`
and `apply` against a real subscription do.
