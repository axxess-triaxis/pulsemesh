# Terraform foundation

Terraform is intentionally limited to provider-neutral structure until a
deployment target, account boundary, and cost envelope are selected. No cloud
resources are created by this foundation. Shared naming/tag conventions live
in `modules/metadata`; environment modules must accept credentials from the
standard provider chain and must never commit state or secret values.

```sh
terraform -chdir=modules/metadata init
terraform -chdir=modules/metadata validate
```
