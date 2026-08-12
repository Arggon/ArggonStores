# Azure deployment and teardown

The stack deploys to Azure Container Apps from CI (`.github/workflows/ci.yml`, `deploy` job) when a push lands on `master`. The workflow authenticates with OpenID Connect (federated credential bound to the `production` GitHub environment), resolves every AppHost parameter from `production`-scoped GitHub secrets/variables, and verifies the deployment with health, CORS, and login smoke tests.

## Teardown (manual, not automated)

Teardown is deliberately **manual** — there is no CI job that destroys the Azure resources. Do not automate it.

1. Log in to the target subscription:
   ```bash
   az login
   az account set --subscription <AZURE_SUBSCRIPTION_ID>
   ```
2. From the AppHost directory, destroy the deployment:
   ```bash
   cd aspire/ArggonStores.AppHost
   aspire destroy --yes
   ```
   `aspire destroy` removes the resources provisioned by `aspire deploy` in the target resource group (`ArggonStoresProd`, region `brazilsouth`).
3. Confirm the resource group is gone:
   ```bash
   az group show -n ArggonStoresProd
   # should fail with ResourceGroupNotFound
   ```

## Cost note

Deploying provisions paid Azure resources: an Azure Database for PostgreSQL Flexible Server, a Container Apps environment, an App Service plan/container registry, and a Log Analytics workspace (plus the Aspire dashboard container app). The Azure Static Web Apps resource (`arggonstores-pos`, free tier) and the app registration carry no direct cost but are **persistent prerequisites** — they survive teardown and feed the `pos-origin` parameter.

Keep deployments running only while needed; use the teardown steps above when the production environment is no longer required.
