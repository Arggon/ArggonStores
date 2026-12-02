# Deploy to production from GitHub Actions

`.github/workflows/deploy.yml` deploys production from GitHub. It replaces the `deployProd` stage of `azure-pipelines.yml` and keeps its safety model: manual start, `master` only, an approval on the `production` environment, the same gates, the zero-percent API rollout and the same smokes.

The workflow never touches Azure by itself. It logs in, writes the environment file and calls `scripts/deploy/deploy-local.sh --ci --allow-commit <sha>`, the same driver a workstation uses. Production runs the images that `.github/workflows/release.yml` published for the commit (`ghcr.io/arggon/arggonstores-api:sha-<commit>`); nothing is built from source during a deploy.

## What a run does

1. Refuses what it cannot run: a branch other than `master`, `api_traffic_shift` without `api_revision_rollout=labeled`, or `migrate-only` together with `migrations_applied`.
2. Checks out the requested commit and verifies that it is on `master`.
3. For the `api` and `db-scripts` images, resolves the digest of the `sha-<commit>` tag and verifies it with `gh attestation verify`. The run stops unless the digest has SLSA provenance produced by `release.yml` from exactly that commit. The digests go to the job summary.
4. Logs in to Azure with the federated identity of the `production` environment. There is no client secret.
5. Writes a `0600` environment file with the repository variables, the environment secrets and the image tag. Secrets reach the job only as environment variables and are never written to the log; runtime tokens are masked with `::add-mask::`.
6. Runs `deploy-local.sh`: run commit gate, run parameters gate, release prechecks, PR-B app-role checks, pending migrations gate, table owners gate, the Data Protection key store check, then `deploy-prod.sh` for the selected mode. The key store check runs before the first change of the run.

## Modes

| `mode` | What runs | Ends with |
|---|---|---|
| `dry-run` (default) | Every gate plus the read-only checks of `deploy-prod.sh` | `DRY RUN OK: nothing deployed` |
| `prechecks-only` | The release prechecks for `prechecks_phase` (and `validate_stage` for `dayB-validate`) as the migrator | `Prechecks-only run ... stopping after the release prechecks` |
| `migrate-only` | The gates, then `apply-migrations.sh apply` up to `migration_target` and `verify`; no `aspire deploy` | `Migrate only: migrations applied and verified` |
| `deploy` | Migrations unless acknowledged with `migrations_applied`, `aspire deploy`, the API rollout, the smokes and the SPA publish | `deploy-local finished` |

The rollout inputs (`api_revision_rollout`, `api_traffic_shift`, `api_prev_bake_minutes`, `api_security_fix`) are used by `deploy` and reported by `dry-run`; `prechecks-only` and `migrate-only` ignore them.

`migrations_applied` acknowledges that the pending migrations were already applied by hand following [migrate-before-deploy.md](migrate-before-deploy.md). It is refused together with `migrate-only`, which applies the migrations itself.

## Releasing

1. Merge to `master` and wait for the **Release Container Images** run of that commit. Until `sha-<commit>` exists, a deploy of that commit stops at the image verification.
2. Dispatch **Deploy production** with `mode=dry-run` and the commit. The run must end with `DRY RUN OK: nothing deployed`. The pending-migrations gate prints what production is missing. Then set the repository variables `EXPECTED_PENDING` (the migration ids the release adds) and `EXPECTED_LAST_APPLIED` (the release head it starts from): every run that can change production refuses to start without them and compares the database against that list.
3. If migrations are pending, apply them first: `mode=migrate-only` with `migration_target=latest`, or by hand and then acknowledge it with `migrations_applied`.
4. Dispatch `mode=deploy` with `api_revision_rollout=labeled` and `api_traffic_shift=false`. The new revision is created from the image at 0% behind the label `rel`, gets its smokes on the label URL, and stays there. Traffic and the SPA are unchanged. This is the moment to review the new revision on `https://api---rel.<rest of the Container App FQDN>` before anyone else gets it.
5. Dispatch `mode=deploy` with `api_revision_rollout=cutover`, the same commit and `api_traffic_shift=false`. The run refuses unless the held revision was deployed from that commit, re-smokes it, shifts 100% to it, checks the public hosts, publishes the SPA and retires the previous revision after `api_prev_bake_minutes`.
6. Verify from outside: `https://arggonstores.com`, `https://api.arggonstores.com/health/ready`, a login in the POS and the storefront.

`api_revision_rollout=off` gives the new revision 100% in the deploy run itself. Use it only for a change that does not need review. `api_traffic_shift=true` shifts right after the label smokes; `api_security_fix=true` deactivates the previous revision immediately instead of after the bake.

Each dispatch waits for the approval of the `production` environment before any step runs.

Run every mode while the production database is up. The automation account `aa-arggonstores-ops` stops `postgres-cl-arggonstores` every day at 22:00 and starts it at 09:00, Argentina time; the gates read the database and the API cannot pass its readiness check while it is stopped.

## The Data Protection key ring

The API encrypts the MercadoPago credentials of every store with ASP.NET Core Data Protection before saving them to `StoreSettings`. The keys of that protection are the key ring. Without a configured store the key ring lives in the memory of the process: a new revision, a restart or a second replica gets a new ring, and what the previous ring protected can no longer be decrypted. Those stores cannot charge with MercadoPago until they link their account again.

`DATAPROTECTION_BLOB_URI` is the blob container where the API persists its key ring (`Parameters:dataprotection-blob-uri` in the AppHost, `DataProtection__AzureBlobStorage__Uri` in the API). Every deploy requires it, and the dry-run reports it:

```
Data Protection key ring: https://<account>.blob.core.windows.net/dataprotection-keys (api_db_identity-…: Storage Blob Data Contributor)
```

`deploy-prod.sh` stops before the first change of a run when the value is not a container URL, when the storage account does not exist in the resource group, or when the identity the API uses for Azure (`api_db_identity-…`, the `AZURE_CLIENT_ID` of the Container App) has neither `Storage Blob Data Contributor` nor `Storage Blob Data Owner` on that account.

To set up the store, from an account that already has a blob data role on it:

```bash
az storage account create -g ArggonStoresProd -n <account> -l <location> --sku Standard_ZRS --https-only --allow-shared-key-access false
az storage container create --account-name <account> -n dataprotection-keys --auth-mode login
az role assignment create --assignee-object-id <object id of api_db_identity> --assignee-principal-type ServicePrincipal \
  --role "Storage Blob Data Contributor" --scope "$(az storage account show -g ArggonStoresProd -n <account> --query id -o tsv)"
```

Then set the repository variable `DATAPROTECTION_BLOB_URI` to `https://<account>.blob.core.windows.net/dataprotection-keys`.

The first revision deployed with the store writes its new keys there. A revision that cannot decrypt the stored credentials never receives traffic: the label smokes of the hold include `/health/ready`, which reports `mercado_pago` as degraded when a store's access token cannot be decrypted. A key ring that only existed in memory and is gone cannot be recovered; the affected stores link MercadoPago again from their store settings.

## Aborting a hold

The hold run prints the names of both revisions and this command:

```bash
AZURE_RESOURCE_GROUP=ArggonStoresProd scripts/deploy/api-revision-rollout.sh abort <new-revision> <previous-revision>
```

Run it from a workstation signed in to Azure. It removes the label and deactivates the held revision; the previous revision keeps 100% and traffic never moved.

## Rolling back

While the previous revision is still active, traffic goes back to it with:

```bash
az containerapp ingress traffic set -g ArggonStoresProd -n api --revision-weight <previous-revision>=100 <new-revision>=0
```

After it was retired, an older commit goes through the same procedure as any release: dispatch `mode=deploy` with that commit. Its images are still in the registry under their own `sha-<commit>` tag, and its gates run against the database as it is now, migrations included.

## Configuration

Repository settings, not code:

| Setting | Content |
|---|---|
| Environment `production` | Required reviewers: the maintainers. Deployment branches and tags: `master` only |
| Federated credential | On the application of the deploy service principal (`github-actions-arggonstores`): issuer `https://token.actions.githubusercontent.com`, subject `repo:Arggon/ArggonStores:environment:production`, audience `api://AzureADTokenExchange` |
| Variables | `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_LOCATION`, `PUBLIC_ORIGIN`, `API_CUSTOM_DOMAIN`, `API_CUSTOM_DOMAIN_CERTIFICATE`, `API_PUBLIC_HOST`, `DATAPROTECTION_BLOB_URI`, `TAXES_ENABLED`, `EMAIL_PROVIDER`, `EMAIL_ACS_ENDPOINT`, `EMAIL_FROM_ADDRESS`, `EMAIL_FROM_DISPLAY_NAME`, `EMAIL_AZURE_CLIENT_ID`, `BILLING_ACUSE_EMAIL_DELIVERY_ENABLED`, `BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED`, `EXPECTED_PENDING`, `EXPECTED_LAST_APPLIED`, `MIGRATION_COMMAND_TIMEOUT`, `MIGRATION_LOCK_TIMEOUT`, `MERCADOPAGO_REDIRECT_URI` |
| Secrets | `JWT_SECRET`, `MERCADOPAGO_CLIENT_ID`, `MERCADOPAGO_CLIENT_SECRET`, `MERCADOPAGO_PLATFORM_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET`, `ADMIN_USERNAME`, `ADMIN_PASSWORD`, `ADMIN_ROLE` |

`AZURE_CLIENT_ID` is the application (client) id of the deploy service principal, the one the federated credential belongs to. `EMAIL_AZURE_CLIENT_ID` is the application id of the API's identity for Azure Communication Services mail; in the Azure Pipelines variable group that value was stored under the name `AZURE_CLIENT_ID`. They are different values.

An empty variable is left out of the environment file, so the scripts apply their defaults: `MIGRATION_COMMAND_TIMEOUT` 900 seconds, `MIGRATION_LOCK_TIMEOUT` 5s, and `MERCADOPAGO_REDIRECT_URI` derived from the public API host.

`API_CUSTOM_DOMAIN_REMOVE` has no repository variable on purpose: removing a bound custom domain is a rollback step that is prepared with the maintainers, not a setting that outlives one deploy.

## When a run fails

| Where | Look at |
|---|---|
| Before `Run the deploy` | The step message. Images that are not published yet, a provenance that does not match the commit, or a login failure (the federated credential subject must name this repository and the `production` environment) |
| Inside `Run the deploy`, before `Deploy: deploy-prod.sh` | A gate refused. Nothing was changed in production; the message says which value to fix |
| Inside `deploy-prod.sh`, before the migrations | The key store check refused: `DATAPROTECTION_BLOB_URI` is not a container URL, its storage account is missing, or the identity of the API has no blob data role on it. Nothing was changed |
| Inside `deploy-prod.sh` | Nothing is changed before the migrations step. After the shift, the log prints the exact traffic command to roll back |
| After a failed step | The job summary shows the active revisions, their traffic and the image of the `api` Container App |

Messages that start with `##vso[` are the logging commands of the old pipeline. GitHub prints them as plain text; read them as ordinary error messages.

## Compared with the Azure Pipelines stage

- One job instead of one task per gate, and `deploy-local.sh` as the only driver: the gates run in the same order and with the same pinned values as on a workstation, enforced when `GITHUB_ACTIONS=true` exactly as they were under `TF_BUILD`.
- The approval comes from the `production` environment in GitHub, the login from OIDC.
- The API and the `db-scripts` job are deployed from the attested images of the commit; the pipeline built the API from source on every deploy.
- The run parameters `migrationCommandTimeout` and `migrationDryRun`, and the one-off operations (`postgresCutover`, `createApiDbPrincipal`, `revokeAppAppendOnly`, `strictAppRoleGate`) were not ported. They stay available in `azure-pipelines.yml` until that pipeline is retired.
- `azure-pipelines.yml` does not set `DATAPROTECTION_BLOB_URI`, so its `deployProd` stage stops at the first check of the wrapper. A deploy has to persist the Data Protection key ring; the pipeline is retired before that setting is added to it.

Until the first GitHub deploy has been validated, `azure-pipelines.yml` keeps its `deployProd` stage. Do not run both against production at the same time: the deploy lock of `deploy-local.sh` is per machine and does not span the two systems.
