# Credentials come from the standard provider chain (for example `az login`).
# No credential is ever a variable in this configuration.
provider "azurerm" {
  subscription_id = var.subscription_id

  # azurerm 5.x registers no resource providers unless asked to.
  resource_providers_to_register = [
    "Microsoft.Compute",
    "Microsoft.Consumption",
    "Microsoft.ContainerRegistry",
    "Microsoft.ContainerService",
    "Microsoft.ManagedIdentity",
    "Microsoft.Network",
    "Microsoft.Storage",
  ]

  features {
    resource_group {
      # `terraform destroy` fails, instead of deleting silently, if someone
      # added resources to the group by hand.
      prevent_deletion_if_contains_resources = true
    }
  }
}
