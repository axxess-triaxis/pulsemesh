terraform {
  required_version = ">= 1.6.0"
}

variable "environment" {
  description = "Deployment environment name."
  type        = string
}

variable "owner" {
  description = "Owning team or service group."
  type        = string
}

locals {
  common_tags = {
    application = "pulsemesh"
    environment = var.environment
    owner       = var.owner
    managed_by  = "terraform"
  }
}

output "common_tags" {
  description = "Common resource metadata for downstream deployment modules."
  value       = local.common_tags
}
