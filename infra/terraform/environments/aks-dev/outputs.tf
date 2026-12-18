output "resource_group_name" {
  description = "Resource group that holds the cluster and the registry."
  value       = azurerm_resource_group.this.name
}

output "node_resource_group_name" {
  description = "Resource group AKS creates for nodes, disks and the load balancer."
  value       = azurerm_kubernetes_cluster.this.node_resource_group
}

output "cluster_name" {
  description = "AKS cluster name."
  value       = azurerm_kubernetes_cluster.this.name
}

output "registry_name" {
  description = "Container registry name, for `az acr build`."
  value       = azurerm_container_registry.this.name
}

output "registry_login_server" {
  description = "Prefix for image repositories in the Helm values."
  value       = azurerm_container_registry.this.login_server
}
