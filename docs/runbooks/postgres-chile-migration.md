# PostgreSQL production migration: Brazil South -> Chile Central (ADR-0013)

**Decision record:** [`ArggonManager/docs/adr/0013-prod-postgres-chile-central.md`](../../ArggonManager/docs/adr/0013-prod-postgres-chile-central.md).
**Task:** `task-postgres-chile-migrate`. **Owner:** DevOps, with Gonzalo at the approval prompts.

Merging the PR that introduced this page does **not** move data and leaves today's behaviour
unchanged (the AppHost parameter and the pipeline variables are optional). Execute this runbook in
one maintenance window; until step 6 the Brazil South server is authoritative.

## Readiness status (2026-11-12)

- [x] IaC merged: `infra/postgres-chile/main.bicep` (PR #1336); AppHost `PublishAsExisting` + pipeline `PG_SERVER`/`POSTGRES_EXISTING_SERVER` pass-through merged.
- [x] DPA draft-3 with both regions merged (PR #1337).
- [x] Legal research merged (PR #1338, `docs/legal/research/2026-11-12-base-legal-transferencia-chile-central.md`); lawyer review deferred (`task-legal-lawyer-review`).
- [x] **Server provisioned** `postgres-cl-arggonstores` in Chile Central (deployment `postgres-cl-provision`, 2026-11-12): PG16, Standard_B1ms, 32 GiB Premium_LRS (autoGrow off), backup 7 days, geo-backup off, HA off, **Entra-only** (password auth disabled), public network + `AllowAllAzureIps`, DB `stores`.
- [x] Entra admins on the new server: `github-actions-arggonstores` (migrator), `api_identity-zte5gyclyjcfe`, `db_scripts_identity-zte5gyclyjcfe`.
- [x] Server left **Stopped** (no compute billing; storage still bills ~US$ 5.3/month prorated). Azure auto-starts it after 7 days → run the cutover within 7 days of 2026-11-12, or start/stop it again.
- [x] **P0 legal:** instrument identified — the **MCA + Microsoft DPA Argentina (Oct 2019)** incorporates the Argentina Standard Contractual Clauses for all Customer Data transfers **out of Argentina** (covers Chile Central + Brazil South). Assessment: [`docs/legal/transfers/2026-11-12-mca-dpa-argentina-transfer-instrument.md`](../legal/transfers/2026-11-12-mca-dpa-argentina-transfer-instrument.md); residual: archive the agreement evidence + confirm the DPA version (does not block the cutover).
- [ ] Variable group `arggonstores-prod` values (cutover step 6) and the production window/approval.


Target server name: `postgres-cl-arggonstores` (Chile Central, same RG `ArggonStoresProd`). Pick a
different name only if it is still globally available; update every `PG_SERVER`/`SERVERNAME` below.

## 0. Preconditions

- [ ] Legal: inventory and consent notice updated by the infrastructure PR; **DPA/Annex A version bump merged** (`task-legal-dpa-chile-central`) — required before activation by Annex 7.3.
- [ ] A recent on-demand backup of the Brazil South server and its PITR timestamp recorded (UTC and ART).
- [ ] The deploy principal (`arggonstores-prod-azure` service connection, `github-actions-arggonstores`) will be added as an Entra admin on the new server.
- [ ] Variable group `arggonstores-prod` values prepared (`PG_SERVER=postgres-cl-arggonstores`, `POSTGRES_EXISTING_SERVER=postgres-cl-arggonstores`) and the new server started (Ready) — set them right before the cutover run.


## Execution record (2026-11-12, manual cutover)

ADR-0013 was executed manually (master did not yet carry the cutover pipeline support; the fast
path stays for future runs once `dev` is promoted). Timeline (ART):

- **Freeze:** active API revision `api--0000026` deactivated (~14:0x ART; no serving revision).
- **Allow-list fix:** the new server needed `azure.extensions=pg_trgm` (copied from the old server)
  plus a restart; `pg_trgm` is used by the `Products` trigram index.
- **Dump/restore:** `pg_dump -Fc` → `pg_restore --clean --if-exists --no-owner --no-acl` (client
  postgres:17 against the PG16 target; the only error was the harmless `SET transaction_timeout=0`,
  unknown on PG16 — with a postgres:16 client there is no such warning). Dump 851 KB, restore ~91 s.
- **Post-restore:** `REASSIGN OWNED BY <entra-admin> TO github-actions-arggonstores` (54/54 public
  tables owned by the migrator), `arggon_app` recreated with the `AddAppDbRole` grants and
  default privileges, extensions = plpgsql + pg_trgm.
- **Verification:** 54 tables compared old vs new, **0 row-count mismatches**; `__EFMigrationsHistory`
  99 rows on both sides; last migration `20261110140000_RevokeNonAppDefinerExecute1291`.
- **Switch:** ACA env `ConnectionStrings__DefaultConnection` set to the new host; revision
  `api--0000027` at 100% and Healthy; `GET /health/ready` 200 on the custom domain and the default
  FQDN; DB-backed `GET /api/config/features` 200; PG `pg_stat_activity` shows `api_identity` connections.
- **Cleanup:** temporary firewall rule and temporary Entra admin removed from both servers; the old
  server was stopped (kept for rollback). Variable group `PG_SERVER` / `POSTGRES_EXISTING_SERVER`
  must be set by the operator before the next deploy.
- **Automation:** runbook republished (22:00–09:00 wrap guard); schedules now fire 22:00 / 09:00 ART
  and both runbook-schedule links pass `SERVERNAME=postgres-cl-arggonstores`.
- **Pins:** `PINNED_PG_SERVER` / pipeline pin / script defaults updated to the new server in this PR.

> **Operational guard:** do not run a production deploy from `master` until `dev` (which carries
> `PublishAsExisting` + `POSTGRES_EXISTING_SERVER`) is promoted; master's old AppHost would revert the
> app to the old server. Set the variable group values first.

## 1. Provision the Chile Central server (DONE 2026-11-12; idempotent re-apply below)

Already provisioned by deployment `postgres-cl-provision` (state: **Stopped**). To re-apply the
module idempotently (no data movement, safe):

```bash
RG=ArggonStoresProd; SERVER=postgres-cl-arggonstores
TENANT=$(az account show --query tenantId -o tsv)
az deployment group create -g "$RG" -n postgres-cl-provision \
  -f infra/postgres-chile/main.bicep \
  -p serverName="$SERVER" tenantId="$TENANT" \
  -p tags='{"cost-center":"arggonstores"}'
az postgres flexible-server show -g "$RG" -n "$SERVER" \
  --query "{state:state,sku:sku.name,storage:storage.storageSizeGB,backup:backup.backupRetentionDays,ha:highAvailability.mode,geo:backup.geoRedundantBackup}" -o json
```

Entra admins are already created (2026-11-12) for the migration identity and both Aspire
identities; the next `aspire deploy` re-declares the latter two idempotently. Reference command:

```bash
OID=$(az ad sp show --id <service-connection-app-id> --query id -o tsv)   # github-actions-arggonstores
az postgres flexible-server microsoft-entra-admin create -g "$RG" -s "$SERVER" \
  --object-id "$OID" --principal-type ServicePrincipal --principal-name github-actions-arggonstores
```

## 2. Pre-flight

- [ ] New server `Ready`, `Standard_B1ms`, 32 GiB, backup retention 7, HA off, geo-backup off, `AllowAllAzureIps` firewall rule, AAD-only auth.
- [ ] `stores` database exists (created by the Bicep module).
- [ ] Run the dump from an **Azure-hosted** runner (the deploy job pattern: psql installed; firewall allows Azure services only). Not from a developer workstation.

```bash
az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv   # -> TOKEN
```


## 3-5. Fast path (recommended for the window): pipeline `postgresCutover=true`

The cutover data step is automated in `scripts/deploy/postgres-cutover.sh` and runs **inside the
production deploy job** (Azure-hosted agent; the deploy principal is an Entra admin on both
servers). It performs steps 3–5 below: freeze the API (deactivate active revisions), `pg_dump`
Brazil South → `pg_restore` Chile Central, recreate `arggon_app` with the migration's grants,
compare row counts of every public table and run `check-table-owners.sh` against the new server.
On failure it reactivates the API; on success the API stays frozen and the following gates,
migrations and `aspire deploy` bring it back up on the new database.

Window procedure:

1. Start `postgres-cl-arggonstores` (Ready) and set the variable group values (`PG_SERVER`,
   `POSTGRES_EXISTING_SERVER`).
2. Queue the manual `master` run of `Arggon.ArggonStores` with **`postgresCutover=true`** and
   approve `production`. Keep `migrateOnly=false` (the step refuses to run with it).
3. The run does: cutover data step → pending-migrations gate → table-owner gate → migrations →
   `aspire deploy` (references the existing server) → smoke tests. Then follow step 6.4 for the
   Automation schedule re-point and step 7/8 for rollback/cleanup.

Manual fallback: steps 3–5 below, executed from an Azure-hosted shell with `PGPASSWORD=<Entra
token>` (the same token/principal mechanics as `apply-migrations.sh`).

## 3. Freeze writes

(Manual fallback; the pipeline fast path above does this automatically.)

```bash
# Deactivate the only active revision: no serving revision -> 503 for the (beta) API.
PREV=$(az containerapp revision list -g ArggonStoresProd -n api --query "[?properties.active].name | [0]" -o tsv)
az containerapp revision deactivate -g ArggonStoresProd -n api --revision "$PREV"
```

## 4. Logical migration (dump -> restore -> roles -> gates) — manual fallback

```bash
# Same Entra token mechanics as scripts/deploy/apply-migrations.sh: az account get-access-token
# --resource-type oss-rdbms, the token in PGPASSWORD, the admin principal name in PGUSER.
export PGPASSWORD="$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)"
OLD=postgres-zte5gyclyjcfe; NEW=postgres-cl-arggonstores; DB=stores
OLDHOST="$OLD.postgres.database.azure.com"; NEWHOST="$NEW.postgres.database.azure.com"
# Dump as the migrator principal (same name on both servers) with the Entra token.
pg_dump -h "$OLDHOST" -U github-actions-arggonstores -d "$DB" -Fc --no-owner --no-acl -f /tmp/stores.dump
pg_restore -h "$NEWHOST" -U github-actions-arggonstores -d "$DB" --no-owner --no-acl --clean --if-exists /tmp/stores.dump
```

Ownership: restoring with `--no-owner` makes the migrator the owner of every object, which is what
the release gates expect. Recreate the `arggon_app` role and its default privileges from migration
`20261024180000_AddAppDbRole` (the EF history is inside the dump, so the migration will not re-run):

```bash
psql "host=$NEWHOST dbname=$DB user=github-actions-arggonstores sslmode=require" \
  -X -v ON_ERROR_STOP=1 -c "CREATE ROLE arggon_app NOLOGIN" || true
# then re-apply the GRANT / ALTER DEFAULT PRIVILEGES statements of AddAppDbRole for the migrator.
```

Gates (fail closed; run all three against the **new** server):

```bash
PG_SERVER=$NEW scripts/deploy/check-table-owners.sh
psql "$NEWCONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -f scripts/db/check-app-role.sql
psql "$NEWCONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -v api_login=arggon_app -v strict=1 -f scripts/db/d3-owner-checks.sql
```

## 5. Row-count sanity check (same statements both sides) — manual fallback

Run `scripts/db/release-postchecks.sql` (or `count(*)` per user table) on old and new and compare
before going further. Any mismatch -> stop and delete the new database/server, keep the old one.

## 6. Cutover

1. Variable group `arggonstores-prod`: set `PG_SERVER=postgres-cl-arggonstores` and
   `POSTGRES_EXISTING_SERVER=postgres-cl-arggonstores` (both non-secret; the second one makes
   `aspire deploy` emit a `PublishAsExisting` reference instead of provisioning a server).
2. Run the deploy pipeline (`migrateOnly=false`): pending-migration gate, migrations, `aspire deploy`
   (now references the existing Chile server; the AppHost adds `stores` DB, the Azure firewall rule
   and the two identities as Entra admins), smoke tests.
3. Reactivate the API if the deploy left a revision inactive; verify:
   ```bash
   az containerapp revision list -g ArggonStoresProd -n api --query "[?properties.active].{name:name,replicas:properties.replicas,health:properties.healthState}" -o json
   curl -fsS https://api.arggonstores.com/health/ready
   ```
4. Repoint the nightly stop (ADR-0013 window 22:00-09:00 ART):
   ```bash
   AA=aa-arggonstores-ops; NEW_ID=$(az postgres flexible-server show -g ArggonStoresProd -n postgres-cl-arggonstores --query id -o tsv)
   PRINCIPAL=$(az resource show -g ArggonStoresProd -n $AA --resource-type Microsoft.Automation/automationAccounts --query identity.principalId -o tsv)
   az role assignment create --assignee-object-id $PRINCIPAL --assignee-principal-type ServicePrincipal \
     --role "PostgreSQL Flexible Server Start/Stop Operator" --scope "$NEW_ID"
   # then update the SERVERNAME parameter of both schedule links to postgres-cl-arggonstores and the
   # schedule times to pg-stop-2200-ART (22:00) / pg-start-0900-ART (09:00), America/Argentina/Buenos_Aires.
   ```

## 7. Rollback

- Before deleting anything: variable group back to the old values (or unset `POSTGRES_EXISTING_SERVER`),
  reactivate the API, and restart the Brazil South server. Data written after the cutover lives only in
  the new server — reconcile or restore from PITR before rolling back the writes.
- The pipeline variable group is the only switch the AppHost reads; reverting it restores the old server.

## 8. Cleanup (after the agreed soak; delete before the 7-day auto-start)

**Deadline:** Azure auto-starts a stopped server after 7 days. The old server was stopped on
2026-11-12, so delete it by **2026-11-18** (or re-stop it if the soak runs longer) to avoid it
running again unnoticed.

Cost note: while the new server exists it bills storage (~US$ 5.3/month for 32 GiB in Chile
Central) even when stopped; compute only bills while Running (the 22:00-09:00 schedule applies
after step 6.4).

- [ ] Delete the old server: `az postgres flexible-server delete -g ArggonStoresProd -n postgres-zte5gyclyjcfe --yes` (backups go with it; keep the pre-cutover backup timestamp in the release manifest).
- [ ] Remove the old Automation role assignment; confirm both schedules now target the Chile server.
- [ ] Update the evidence path in the task (`arggon comment task-postgres-chile-migrate`) and the runbooks' server references if any remain.
