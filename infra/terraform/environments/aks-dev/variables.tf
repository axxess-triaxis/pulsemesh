variable "subscription_id" {
  description = "Azure subscription that pays for the cluster."
  type        = string

  validation {
    condition     = can(regex("^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$", var.subscription_id))
    error_message = "subscription_id must be a subscription GUID."
  }
}

variable "environment" {
  description = "Environment name, used in resource names and tags."
  type        = string
  default     = "dev"

  validation {
    condition     = can(regex("^[a-z][a-z0-9]{1,9}$", var.environment))
    error_message = "environment must be 2 to 10 lowercase letters or digits, starting with a letter."
  }
}

variable "owner" {
  description = "Owning team, used as a tag. Do not put personal details here."
  type        = string
  default     = "platform"
}

variable "location" {
  description = "Azure region."
  type        = string
  default     = "centralindia"
}

variable "registry_name" {
  description = "Globally unique name for the container registry, 5 to 50 letters or digits."
  type        = string

  validation {
    condition     = can(regex("^[a-zA-Z0-9]{5,50}$", var.registry_name))
    error_message = "registry_name must be 5 to 50 letters or digits."
  }
}

variable "kubernetes_version" {
  description = "Kubernetes minor version, or null for the AKS default. The chart needs 1.30 or newer."
  type        = string
  default     = null
}

variable "node_vm_size" {
  description = "Node size. AKS system node pools need at least 4 vCPUs and do not support the B series."
  type        = string
  default     = "Standard_D4as_v5"

  validation {
    condition     = !can(regex("^Standard_B", var.node_vm_size))
    error_message = "AKS does not support B-series sizes for system node pools."
  }
}

variable "node_count_max" {
  description = "Upper limit for the cluster autoscaler. This is the main limit on node spending."
  type        = number
  default     = 2

  validation {
    condition     = var.node_count_max >= 1 && var.node_count_max <= 3
    error_message = "node_count_max must be between 1 and 3 in this small environment."
  }
}

variable "api_server_authorized_ip_ranges" {
  description = "CIDR ranges allowed to reach the Kubernetes API server, for example your own address as x.x.x.x/32."
  type        = set(string)

  validation {
    condition = length(var.api_server_authorized_ip_ranges) > 0 && alltrue([
      for range in var.api_server_authorized_ip_ranges :
      can(cidrhost(range, 0)) && !endswith(range, "/0")
    ])
    error_message = "Give at least one valid CIDR range. Opening the API server to the whole internet is not allowed."
  }
}

variable "monthly_budget_amount" {
  description = "Monthly budget in the billing currency of the subscription, which may not be US dollars."
  type        = number

  validation {
    condition     = var.monthly_budget_amount > 0
    error_message = "monthly_budget_amount must be positive."
  }
}

variable "budget_contact_emails" {
  description = "Addresses that receive budget alerts. Set them in the uncommitted terraform.tfvars."
  type        = list(string)

  validation {
    condition     = length(var.budget_contact_emails) > 0
    error_message = "At least one budget contact is required."
  }
}
