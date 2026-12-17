# A budget sends email. It does not stop or delete anything, and Azure cost data
# arrives hours late. The real limits are node_count_max and `terraform destroy`.
resource "azurerm_consumption_budget_subscription" "this" {
  name            = "budget-${local.name}"
  subscription_id = "/subscriptions/${var.subscription_id}"
  amount          = var.monthly_budget_amount
  time_grain      = "Monthly"

  time_period {
    start_date = "${formatdate("YYYY-MM", plantimestamp())}-01T00:00:00Z"
  }

  # Subscription scope, because a budget on the main resource group would not
  # see the node resource group.
  filter {
    dimension {
      name   = "ResourceGroupName"
      values = [local.resource_group_name, local.node_resource_group_name]
    }
  }

  dynamic "notification" {
    for_each = toset(["50", "80", "100"])

    content {
      operator       = "GreaterThanOrEqualTo"
      threshold      = tonumber(notification.value)
      threshold_type = "Actual"
      contact_emails = var.budget_contact_emails
    }
  }

  notification {
    operator       = "GreaterThanOrEqualTo"
    threshold      = 100
    threshold_type = "Forecasted"
    contact_emails = var.budget_contact_emails
  }

  lifecycle {
    # The start date is only right on creation; a later month must not
    # replace the budget.
    ignore_changes = [time_period]
  }
}
