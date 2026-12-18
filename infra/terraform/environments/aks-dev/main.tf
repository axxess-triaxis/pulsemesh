locals {
  name = "pulsemesh-${var.environment}"

  # Named explicitly because AKS puts the nodes, disks and load balancer, which
  # are most of the cost, in this second group. The budget has to cover both.
  resource_group_name      = "rg-${local.name}"
  node_resource_group_name = "rg-${local.name}-nodes"
}

module "metadata" {
  source = "../../modules/metadata"

  environment = var.environment
  owner       = var.owner
}

data "azurerm_client_config" "current" {}

resource "azurerm_resource_group" "this" {
  name     = local.resource_group_name
  location = var.location
  tags     = module.metadata.common_tags
}

# The registry keeps its public endpoint; pulls and pushes still need Entra ID
# sign-in. The owner chose this on 2026-12-18 for a short-lived development
# cluster: closing it needs the Premium tier and a private endpoint, about $58
# a month instead of $5, and then laptop pushes and `az acr build` need extra
# networking. See "Registry access" in docs/KUBERNETES_RUNBOOK.md.
resource "azurerm_container_registry" "this" {
  name                = var.registry_name
  resource_group_name = azurerm_resource_group.this.name
  location            = azurerm_resource_group.this.location
  sku                 = "Basic"
  admin_enabled       = false
  tags                = module.metadata.common_tags
}

resource "azurerm_kubernetes_cluster" "this" {
  name                = "aks-${local.name}"
  resource_group_name = azurerm_resource_group.this.name
  node_resource_group = local.node_resource_group_name
  location            = azurerm_resource_group.this.location
  dns_prefix          = local.name
  kubernetes_version  = var.kubernetes_version
  sku_tier            = "Free"

  automatic_upgrade_channel = "patch"
  node_os_upgrade_channel   = "NodeImage"

  # Sign-in is through Microsoft Entra ID only. There is no shared admin
  # kubeconfig, so none ends up in Terraform state.
  local_account_disabled            = true
  role_based_access_control_enabled = true

  azure_active_directory_role_based_access_control {
    tenant_id          = data.azurerm_client_config.current.tenant_id
    azure_rbac_enabled = true
  }

  api_server_access_profile {
    authorized_ip_ranges = var.api_server_authorized_ip_ranges
  }

  default_node_pool {
    name                        = "system"
    vm_size                     = var.node_vm_size
    temporary_name_for_rotation = "systemtmp"
    auto_scaling_enabled        = true
    min_count                   = 1
    max_count                   = var.node_count_max
    os_disk_size_gb             = 64
    tags                        = module.metadata.common_tags

    upgrade_settings {
      max_surge = "1"
    }
  }

  # Node auto-provisioning stays off: it could add nodes beyond node_count_max.
  node_provisioning_profile {
    mode = "Manual"
  }

  identity {
    type = "SystemAssigned"
  }

  # Cilium enforces the NetworkPolicy objects in the Helm chart.
  network_profile {
    network_plugin      = "azure"
    network_plugin_mode = "overlay"
    network_data_plane  = "cilium"
    network_policy      = "cilium"
    load_balancer_sku   = "standard"
  }

  tags = module.metadata.common_tags

  # The budget alert must exist before anything that costs real money.
  depends_on = [azurerm_consumption_budget_subscription.this]

  lifecycle {
    # The cluster autoscaler owns the current node count.
    ignore_changes = [default_node_pool[0].node_count]
  }
}

# Lets the nodes pull images without a registry password.
resource "azurerm_role_assignment" "kubelet_pulls_images" {
  scope                            = azurerm_container_registry.this.id
  role_definition_name             = "AcrPull"
  principal_id                     = azurerm_kubernetes_cluster.this.kubelet_identity[0].object_id
  principal_type                   = "ServicePrincipal"
  skip_service_principal_aad_check = true
}

# With local accounts disabled, whoever runs Terraform needs an explicit grant.
resource "azurerm_role_assignment" "deployer_cluster_admin" {
  scope                = azurerm_kubernetes_cluster.this.id
  role_definition_name = "Azure Kubernetes Service RBAC Cluster Admin"
  principal_id         = data.azurerm_client_config.current.object_id
}
