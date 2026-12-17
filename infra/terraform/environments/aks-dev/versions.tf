terraform {
  required_version = ">= 1.6.0, < 2.0.0"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
  }

  # Partial configuration: the storage account details come from an uncommitted
  # backend.hcl (see backend.hcl.example). State can contain sensitive values
  # and must never be committed.
  backend "azurerm" {}
}
