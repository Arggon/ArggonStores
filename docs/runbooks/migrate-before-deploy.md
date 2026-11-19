# Apply database migrations before a prod deploy (#734, #820)

> **ADR-0013 executed 2026-11-12:** production uses `postgres-cl-arggonstores` (Chile Central)
> with the 22:00–09:00 ART stop. See `docs/runbooks/postgres-chile-migration.md` for the cutover
> record and `task-postgres-chile-cutover`.

> **Policy:** when, how often and with which gates prod deploys happen is set by the
> [production deploy policy](../../ArggonManager/docs/runbooks/prod-deploy-strategy.md)
> (release manifest, backups/PITR, migration split D1/D2/D3, rollback). This page covers the
> mechanics of applying migrations.

Prod no longer runs EF migrations at API startup: `scripts/deploy/deploy-prod.sh` passes
`Parameters__db_automigrate=false`. Several replicas could race on startup, and a long
migration failed health checks. Dev, staging and E2E may still auto-migrate.

## Gate

`deploy-prod.sh` fails before `aspire deploy` unless `MIGRATIONS_APPLIED=yes`. Only lowercase
`yes` counts (`YES`, `Yes`, `true` or `1` don't), including when running `deploy-prod.sh` by
hand. There are two ways to satisfy it.

### Automated (default for manual master deploys, #820)

The prod server `postgres-cl-arggonstores` (RG `ArggonStoresProd`, database `stores`) only
accepts Microsoft Entra sign-in; password auth is off. The deploy step runs under the
`arggonstores-prod-azure` service connection (AzureCLI@2), whose service principal is a
Microsoft Entra admin on the server. Before `aspire deploy` it runs
`scripts/deploy/apply-migrations.sh apply`:

1. `dotnet tool restore` (dotnet-ef pinned in `.config/dotnet-tools.json`) and `dotnet restore` of the API startup project (so a clean hosted agent has `project.assets.json` before `dotnet ef`; see build 636 / NETSDK1004), then
   `dotnet ef migrations bundle -p src/api/ArggonStores.Infrastructure -s src/api/ArggonStores.Api
   --self-contained -r linux-x64` from the exact commit being deployed. The build uses a
   placeholder connection string: no token exists yet.
2. `az account get-access-token --resource-type oss-rdbms` gets an Entra token. The Postgres
   user name is the admin `principalName` whose `objectId` matches the token's `oid` claim
   (`az postgres flexible-server microsoft-entra-admin list`), so nothing is configured by hand.
3. The bundle runs with `ConnectionStrings__DefaultConnection` =
   `Host=postgres-cl-arggonstores.postgres.database.azure.com;Port=5432;Database=stores;Username=<admin principal>;Password=<token>;SSL Mode=Require;Command Timeout=900;Options=-c lock_timeout=5s`.
   See [Timeouts](#timeouts) for both values and how to override them.
4. Success sets `MIGRATIONS_APPLIED=yes` for the gate (and as output variable
   `deployProd.MIGRATIONS_APPLIED`). Any failure stops the deploy before `aspire deploy`:
   no token, the principal not an Entra admin, the build, or a migration.

Secrets: the token and the connection string live only in shell variables and that env var,
never in argv (no `--connection`; argv shows in `ps` and `/proc/*/cmdline`), never echoed,
no `set -x`. Both are registered with `##vso[task.setsecret]`. Tokens expire after about an
hour; one is fetched right before each use. Re-running is safe, because applying an
already-applied set is a no-op.

## DEFINER mint owner (migrator membership)

SECURITY DEFINER helpers (purge mint, attempt purge, constancia release/audit, …) are pinned
to the owner of `public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)`
(#1196). That owner must be **NOLOGIN** in prod and must **own** the tables those functions
touch (or hold SELECT+UPDATE+DELETE on attempt tables / the constancia rights the release
path needs).

**Deploy requirement:** the identity that runs EF migrations (the Azure migrator / bundle
principal) must be a **member of that mint-owner role** (or be the owner). Otherwise
`ALTER FUNCTION … OWNER TO` in #1196 fails, and a grant-only mint owner without full
SELECT/UPDATE/DELETE on attempt tables is rejected at migration time (would 42501 at purge
runtime). Confirm with:

```sql
SELECT pg_get_userbyid(p.proowner) AS mint_owner, r.rolcanlogin, r.rolsuper
FROM pg_proc p JOIN pg_roles r ON r.oid = p.proowner
WHERE p.oid = 'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)'::regprocedure;
SELECT pg_has_role(current_user, pg_get_userbyid(
  (SELECT proowner FROM pg_proc WHERE oid =
    'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)'::regprocedure)
), 'member');
```

After migrate, run `psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -f scripts/db/check-app-role.sql`
as a **non-superuser**. On Day C after M57, do not use that repo copy: run the kit's pinned files as in the #1291 hard stop below (RELEASE-PLAN.md W4 07:50 hard stop). `-v migrator` is required whenever the migrator holds Postgres 16's
implicit ADMIN-only membership in `arggon_app` (it created the role); only that exact
membership of that role is accepted (see `ArggonManager/docs/runbooks/app-db-role.md` step 3). It also fails
when any role besides `arggon_app` or the owner can EXECUTE a SECURITY DEFINER helper, and prints
the path (including `SET ROLE` memberships). Don't pass `-v app_member_execute=<role>` in prod
before PR-B; PR-B's release sets it to the API login's exact name under Security's gate (see the
same runbook). An admin's SET ROLE membership into the owner is accepted only with
`-v admin_set_role=<exact role>`, and only **owner-only**: `admin -> owner` or `admin -> <-v migrator> -> owner`, every hop SET-only
(set=t, inherit=f), a non-superuser owner, and no superuser / `arggon_app` / `azure_pg_admin` /
app-member / api-like role on the path (see app-db-role.md). Every other SET path fails. Before #1291 step 3 O5,
the API login (`-v api_login`, else the hard-coded `api_identity-zte5gyclyjcfe`) fails the check if it is
the admin or on an admin path, and an explicit `-v api_login` fails if `app_member_execute` names a different role.
Option B (#1291): L1/L2 are hard-coded to `api_identity-zte5gyclyjcfe` and `db_scripts_identity-zte5gyclyjcfe`;
`-v api_login=api_identity-zte5gyclyjcfe` / `-v db_scripts_login=db_scripts_identity-zte5gyclyjcfe` are optional
cross-checks that FAIL if they differ. The exception holds until #1291 step 3 (IaC) is completed on prod or Day C + 14 days, whichever is first. `c_dayc_expiry` is the ART calendar date Day C + 14; the exception holds through that date inclusive (ART today ≤ `c_dayc_expiry`) and is expired from 00:00 ART the next day. It is inert (WARNING, nothing accepted) once expired or when M57 is absent or the history is unreadable; a Day C run on prod that exits 0 with that WARNING is a STOP (app-db-role.md). It needs M57,
and covers only the three named lines on the 10 helpers (app-db-role.md, incl. the Day C checklist:
`Retention:OperationalPurgeEnabled`, `Billing:PlatformInvoicingEnabled` and `PlatformAdmin:Enabled` effective false). The step 3 PR removes all three constants
(and L1/L2 with them) and never changes or bumps the date. Values: `rehearsaladmin` for the clone re-baseline (expect the NOTICE),
and on prod the ops admin identity from #1291 step 3, never the API login.
The same `-v migrator`
also enables Security's temporary R-D2 exception: the LOGIN migrator may own exactly the 10
named SECURITY DEFINER helpers (fixed signatures, `R-D2:` NOTICE per function) until the
NOLOGIN-owner D3 release; any other LOGIN owner or DEFINER still fails (same runbook, D3 section). A pass **only
counts** from a non-superuser session. **`arggon.check_ci` must NEVER be set in prod.**
Any session can set it — it is a user-settable GUC, not a security boundary — so treat the
exemption as CI / Testcontainers-only by convention. A superuser session without that GUC
fails loudly on purpose.

## Attempt tables append-only + ART as-of (#1170 / #1202)

Apply **after** the DEFINER ownership pin (#1196 / PR #1200). `CREATE OR REPLACE FUNCTION`
for `platform_subscription_*_attempts_purge_expired` preserves the existing owner when the
replacing role is the owner or a member of it; a replace attempted by a non-member is
**refused** (fails safely) — it is not recreated under the wrong owner. The migrator must
therefore be a **member of the mint-owner role** #1200 pins (or be that owner).

**LegalHold (Security P3):** attempt `LegalHold` is set only at INSERT (`Attempt.Create(...)`).
App grants are SELECT+INSERT; BEFORE UPDATE blocks every UPDATE (including LegalHold), and
that block applies to SECURITY DEFINER callers too. There is no post-insert hold path in
product yet — do **not** add a flip DEFINER alone. If Legal later needs to place a hold on
an existing row, the PR must also add a **trigger exemption** (mirror how DEFINER purge is
allowed to DELETE while UPDATE stays blocked), or redesign away from UPDATE.

**Replica-mode bypass:** `SET session_replication_role = replica` disables user triggers
(including the append-only BEFORE UPDATE / BEFORE TRUNCATE guards). That is a bootstrap /
Testcontainers seeding tool only — never use it in app or migrator paths against prod data.
The append-only contract assumes `session_replication_role = origin` (default).

**p_as_of:** required (NULL → 22004); must be ≤ ART today (`America/Argentina/Buenos_Aires`);
ART today is allowed. Flags stay off.


## Timeouts

Since #826 (item c), the automated apply bounds both waits (before, it ran with `Command Timeout=0`
and no lock_timeout, so DDL could queue behind app locks and block every reader behind it):

| Env var | Default | Effect |
|---|---|---|
| `MIGRATION_LOCK_TIMEOUT` | `5s` | Session `lock_timeout` from connection start (`Options=-c lock_timeout=...`). DDL that can't get its lock in time fails with `55P03` instead of queueing. Postgres duration: `500ms`, `5s`, `2min`; `0` = none. |
| `MIGRATION_COMMAND_TIMEOUT` | `900` | Npgsql `Command Timeout` in seconds for each statement; `PosDbContextFactory` honors an explicit value. `0` = none (the pre-#826 behavior). |

An empty value means the default (`5s` / `900`), because ADO passes unset pipeline variables as
empty strings. Invalid values stop the script with exit 2 before any build or token. The step log names the
cause when the bundle fails on either timeout.

**Prod deploy stage:** `azure-pipelines.yml` passes `MIGRATION_COMMAND_TIMEOUT` to
`deploy-prod.sh` explicitly, defaulting to `900` (an unset or empty value also resolves to 900,
because `coalesce` skips both). A `MIGRATION_COMMAND_TIMEOUT` value in variable group
`arggonstores-prod` overrides it. A queue-time override only works if the variable is also defined
in the pipeline's UI with "Let users override this value when running this pipeline"; it isn't
today, so use the variable group. `MIGRATION_LOCK_TIMEOUT` is not mapped, so prod keeps `5s`.
For one run, the `migrationCommandTimeout` runtime parameter overrides both (see
[Release-prep parameters](#release-prep-parameters)); no variable-group change is needed.

`0` (no command timeout) is for the **D2 release only** (`AddCatalogOwnership`, see
[catalog-ownership-migration.md](catalog-ownership-migration.md)). It is never the standing
default: `lock_timeout` only bounds waiting for a lock, and once a statement holds ACCESS
EXCLUSIVE nothing client-side cancels it.

#### REQUIRED: D2-only `MIGRATION_COMMAND_TIMEOUT=0` (set, then delete)

Gonzalo does these by hand; agents don't change the variable group.

1. **Before queuing the D2 deploy:** in ADO > Pipelines > Library > `arggonstores-prod`, add
   `MIGRATION_COMMAND_TIMEOUT` = `0` (plain, not secret) and save.
2. **Verify:** the group shows `MIGRATION_COMMAND_TIMEOUT = 0`, and in the D2 run the migrate
   step logs `Postgres Entra sign-in as ... (lock_timeout=5s, command timeout 0s; 0 = none)`.
3. Run D2 in the maintenance window. With no command timeout the run is still bounded by the
   deploy job's `timeoutInMinutes: 55` (which also covers the bundle build, `aspire deploy` and the
   smoke tests) and by the Entra token's ~1h lifetime. If the migration may run longer than about
   30 minutes on prod data, apply it by hand with `MIGRATIONS_APPLIED=yes` instead.
4. **Right after D2 (success or failure):** delete `MIGRATION_COMMAND_TIMEOUT` from
   `arggonstores-prod` and save. That returns prod to the 900s default.
5. **Verify:** the variable is gone from the group, and the next prod deploy's migrate step
   logs `command timeout 900s`. Record both steps in the D2 release manifest.

#### If a migration is stuck

Killing the agent or hitting the job timeout drops the client, but the backend can keep running
the statement and holding its locks. As the migrator (or an Entra admin):

1. Find it: `SELECT pid, state, now() - query_start AS runtime, wait_event_type, left(query, 120)
   FROM pg_stat_activity WHERE datname = current_database() AND state <> 'idle' ORDER BY query_start;`
2. Cancel it: `SELECT pg_cancel_backend(<pid>);` The migration's transaction rolls back
   (use `pg_terminate_backend(<pid>)` only if cancel doesn't take effect).
3. Confirm no locks remain on the target tables (`pg_locks` joined to `pg_stat_activity`), find
   the cause, then re-run the deploy (or the manual migration).

- Migrations that `SET lock_timeout = 0` before `CREATE INDEX CONCURRENTLY` (#799/#800,
  `AddAttentionAndRestoreIndexes`) still work: a session `SET` overrides the startup value, and
  their `RESET lock_timeout` goes back to 5s. Migrations with `SET LOCAL lock_timeout = '5s'`
  are unchanged.
- A failed statement rolls back its transaction. For a non-transactional step (CONCURRENTLY),
  a command timeout can leave an INVALID index; the #800 migrations repair that on re-run.
  Re-run from a new process.
- **Advisory lock on CONCURRENTLY failure (#1003a / #1080):** migrations that take
  `pg_try_advisory_lock` around `CREATE INDEX CONCURRENTLY` (e.g. key `7591003` in
  `AddRetentionSchema1003a`) release the lock only after a successful validity check. If the
  CONCURRENTLY statement fails, the advisory lock stays held **until the session closes**. The
  apply-migrations client drops the connection on failure, so the lock is released then — no
  code change needed. If you see `Advisory lock … is held; retry once it finishes`, wait for
  the failed session to disconnect (or `pg_terminate_backend` it), drop any INVALID leftover
  index the migration renames on re-run, then re-run the deploy.
- **lock_timeout failure:** find the blocker (`pg_stat_activity`, `pg_locks`), wait for it or
  end it, then re-run. Don't raise the lock timeout to get past a busy table.
- **Lock modes to plan for.** `ALTER TABLE … ADD COLUMN` takes `ACCESS EXCLUSIVE` on the table
  until commit (it blocks reads too, so it's the lock most likely to hit `lock_timeout` on a busy
  table). `ADD CONSTRAINT … FOREIGN KEY` takes `SHARE ROW EXCLUSIVE` on the table **and on the
  referenced table**, so writers to either one block it. Unless the constraint is added
  `NOT VALID`, FK validation scans the whole table inside that lock, and the scan counts against
  the 900s command timeout. For large tables, add the FK `NOT VALID`, then run
  `VALIDATE CONSTRAINT` in a separate transaction (it only takes `SHARE UPDATE EXCLUSIVE`, so
  reads and writes continue). The same applies to `CHECK` constraints.
- **Known-long migration** (big backfill, large CONCURRENTLY build): apply it by hand with
  `MIGRATIONS_APPLIED=yes` per the runbook, or run the script with
  `MIGRATION_COMMAND_TIMEOUT=0` (keep the lock timeout). The Entra token lasts about an hour
  regardless.
- Manual runs that put their own `Command Timeout=0` in `ConnectionStrings__DefaultConnection`
  (backfill-payment-ids.md, catalog-ownership-migration.md) keep it: an explicit value is honored.
  Add `;Options=-c lock_timeout=5s` to get the same fail-fast lock behavior by hand.

`DRY_RUN=1` never writes: it gets a token and only runs `dotnet ef migrations list`
(read-only; pending ones have no "(Applied)" marker). It fails if sign-in fails.

**Check by hand (read-only):** from the repo root of a trusted machine with the .NET SDK
pinned by `global.json` and the repo's tools restored (`dotnet tool restore`; the script also
runs it), signed in with `az login` as a principal that is an Entra admin on the server, run
`AZURE_RESOURCE_GROUP=ArggonStoresProd scripts/deploy/apply-migrations.sh list`.
`DEPLOY_DRY_RUN` is fixed at `'0'` in the YAML and can't be set at queue time; a pipeline
DRY_RUN needs a reviewed one-off change to `'1'`.

### Entra admin for the deploy principal

The `arggonstores-prod-azure` principal was added as a Microsoft Entra admin on the server
(Gonzalo, #820 Option A; unrelated to #1291's withdrawn option A). Existing admins `api_identity-zte5gyclyjcfe` and
`db_scripts_identity-zte5gyclyjcfe` stay. To check it:
`az postgres flexible-server microsoft-entra-admin list -g ArggonStoresProd -s postgres-cl-arggonstores`.
To undo it: `az postgres flexible-server microsoft-entra-admin delete -g ArggonStoresProd -s postgres-cl-arggonstores -i <objectId>`.
Without it, every automatic deploy stops at the migrations step, and only a manual run
with `migrationsApplied` can deploy.

Backups: Azure Flexible Server automated backups give point-in-time restore. For a risky
migration (large table rewrite, data backfill), take and verify an explicit backup first
and run the release through the manual path below.

### Manual (runtime parameter)

If the migrations were applied by hand (or the deploy principal can't sign in), run the
pipeline manually (Run pipeline > master) and tick the runtime parameter
**`migrationsApplied`** ("Prod migrations already applied by hand"). It defaults to false
and maps to `MIGRATIONS_APPLIED=yes`, which skips the bundle step; no UI pipeline variable is
needed. When running `deploy-prod.sh` by hand, only lowercase `yes` skips it.

Manual steps:

1. Check whether the release adds migrations: compare `src/**/Migrations/` between the
   deployed commit and the release commit, or `dotnet ef migrations list` against prod.
2. If any are pending, take a backup first, then apply them with the EF bundle from the
   release commit, with `Command Timeout=0` (no bound; see [Timeouts](#timeouts)), from a fresh process. Re-run from a new process
   on failure; never retry inside an open session. Worked example: step 2 of
   [backfill-payment-ids.md](backfill-payment-ids.md).
3. Verify (no pending migrations, no INVALID indexes:
   `select indexrelid::regclass from pg_index where not indisvalid;`), then run the
   pipeline with `migrationsApplied` ticked.

## Release-prep parameters

Three runtime parameters of the manual prod deploy (Run pipeline > master) support a staged
release (schema first, app later). A separate read-only path, `releasePrechecksOnly`, is
documented in [Release prechecks only (G7)](#release-prechecks-only-g7). Their defaults change nothing: with all three at their
default the compiled pipeline is identical to before (the validation and migrate-only steps are
inserted only when a value differs). The deploy stage still runs only on a manual master run,
and still needs the `production` environment approval.

| Parameter | Default | Effect |
|---|---|---|
| `migrateOnly` | `false` | Runs the read-only gates (pending-migrations list, table owners), then applies the migrations bundle (up to `migrationTarget`) and verifies it, then stops. `deployProd`, the only step that runs `aspire deploy` (and the POS publish and smokes), is skipped. Can't be combined with `migrationDryRun` or `migrationsApplied`. |
| `migrationTarget` | `latest` | Only with `migrateOnly`. A migration ID of the release commit (`20261024123007_Name`, regex `^[0-9]{14}_[A-Za-z0-9_]+$`, and the file must exist under `src/api/ArggonStores.Infrastructure/Migrations`). The bundle stops at it; verify then requires last applied = target and nothing pending up to it (later ones may stay pending). `latest` = this commit's newest migration. |
| `migrationCommandTimeout` | `default` | Per-run `MIGRATION_COMMAND_TIMEOUT` in whole seconds (`0` = no command timeout, allowed only with `migrateOnly`). `default` keeps the variable-group value or `900`. Applies to both the migrate-only step and `deployProd`. |

Validation (`scripts/deploy/check-run-parameters.sh`, then `apply-migrations.sh`) runs before
any DB action, and a bad value is never echoed. Values reach scripts only through env.

**Forward only.** A bundle given an already-applied migration would run `Down` for everything
after it. A target run refuses that: the target must be pending or already the last applied
(a no-op re-run). Rolling back to a target is a manual, reviewed step (see the release plan's
rollback table), never a pipeline run.

**Pending-list gate per wave.** In a target run the gate (`apply-migrations.sh list`) reads
the expected list (`EXPECTED_PENDING` + `EXPECTED_LAST_APPLIED` at queue time, or a committed
`release/expected-pending.txt`) as the **release's** ordered list: its `applied:` head plus
every release migration. It derives the wave from prod: prod's last applied ID must be on that
list before `migrationTarget`, and what is pending must be exactly the rest of the list, in
order. So the same release list (the Day A list) serves W1, W2, W3 and W4. It fails (exit 1)
on any extra, missing or out-of-order migration, or when the target is already applied, and
exits 2 before any sign-in when the target isn't on the list, the head is missing, or the list
isn't strictly ascending. A target run with **no** expected list (neither `EXPECTED_PENDING`
nor `release/expected-pending.txt`) also exits 2 before sign-in: a staged wave is never applied
uncompared. A run without a target (a normal deploy, or `migrateOnly` with `latest`) still
compares the list exactly when one is set, and only warns when none is.

**Next wave only.** A target run's list must also declare the release plan's wave heads
(W1–W4) as boundaries: `wave: <id>` lines in the file, or `wave:<id>` tokens in
`EXPECTED_PENDING` (they are markers, not extra pending IDs; runs without a target ignore them).
The boundaries must be unique, ascending, on the list, and the last pending ID must be one.
Prod may be at the wave start or partway into the wave (a resume, see
[If the migration step fails](#if-the-migration-step-fails)), but not before the wave start.
Before sign-in, the gate exits 2 when there are no boundaries or `migrationTarget` isn't one. After
the read-only history read, and before anything is applied, it exits 2 when prod hasn't reached
the boundary before the target: e.g. targeting W4 while W2 or W3 is still pending. So no run can
skip the post-W2 grant assertions or a go/no-go between waves. List format: a file is normalized
(CRLF, surrounding spaces, `#` comments); a CR or any other non-ID character inside
`EXPECTED_PENDING` exits 2; duplicate IDs, an unordered list or an empty pending list (target not
on it) exit 2.

**Recommended values (release plan Day A / Day B):**

| Run | `migrateOnly` | `migrationTarget` | `migrationCommandTimeout` |
|---|---|---|---|
| Day A, W1 (D2 batch, maintenance window) | `true` | the W1 head migration ID | `0` |
| Day A, W2 (D3) | `true` | the W2 head migration ID | `900` |
| Day B, migrate-only wave(s) | `true` | the wave's head migration ID | `900` |
| Day B, normal deploy (nothing left pending) | `false` | `latest` | `900` (or `default`) |

Read the IDs from the release plan of the release commit; the pipeline rejects an ID that isn't
in that commit. Each run logs `command timeout <n>s` at sign-in; record it in the release
manifest. Because `0` is set per run, there is nothing to delete from the variable group
afterwards (unlike the D2-only variable in [Timeouts](#timeouts)).

## Release prechecks only (G7)

A fourth runtime pair, `releasePrechecksOnly` (default `false`) and `releasePrechecksPhase`
(`dayA`, `dayB`, `dayA-post`, `dayB-post` or `dayB-validate`, default `dayB`; the next-release
matrix is in [Next release phase matrix](#next-release-phase-matrix-2026-11-13-deferred-dev--master-promotion-0-pending-migrations):
`dayB-post` only. `dayA-post` is described in
[dayA-post](#daya-post-after-w2-before-w3), the post-deploy phase in
[dayB-post](#dayb-post-post-deploy-hard-stop-2026-11-12-day-c-after-w4m57-and-the-next-releases-post-deploy-check)
and the Day B gates in [dayB-validate](#dayb-validate-day-b-before-w3-day-b-vb1-slot-after-w3-day-c-run-0)). For `dayB-post`/`dayA-post` it runs the pinned release-postchecks.sql as
the migrator (`github-actions-arggonstores`), then runs `scripts/db/d3-owner-checks.sql`
non-strict (no `-v strict`) in **both** phases, and then stops. It does not apply migrations, does
not run `aspire deploy`, and does not start the `db-scripts` job. The compiled `deploy` job is
absent when the parameter is true; a slim Microsoft-hosted job takes its place. G5 and G6 are
not in this job (Data: no — every `migrateOnly` run still re-runs them before apply). Day A
**does** run `d3-owner-checks.sql` (Data: yes), and so does dayB, because dayB is only queued
after W2.

The job still uses the `production` environment, so it is gated by check **2** (Gonzalo's
approval), check **12** (branch control, `refs/heads/master` only) and check **15** (exclusive
lock). Those are the environment checks (older docs that said 13/14/15 for this trio were
stale). The approval card still reads "Approve the ArggonStores production deploy (master)." —
on a prechecks-only run that card is for the read-only kit precheck, not a deploy. Service
connection and variable group approvals, if still configured (checks 13 and 14 in
[azure-deploy.md](../../ArggonManager/docs/azure-deploy.md)), may also prompt.

`check-run-parameters.sh` refuses `releasePrechecksOnly` together with any migrate or deploy
flag (`migrateOnly`, `migrationDryRun`, `migrationsApplied`, a non-`latest` target, a timeout
override, or any API rollout parameter), refuses a non-master branch, and requires
`releasePrechecksPhase` to be `dayA`, `dayB`, `dayA-post`, `dayB-post` or `dayB-validate`. The wrapper verifies both kit sha256 pins
(`release-prechecks.sql` and `d3-owner-checks.sql`) before any token is fetched, signs in with
an Entra `oss-rdbms` token the same way [the table-owner gate](#gate) does, sets
`PGOPTIONS='-c default_transaction_read_only=on'` on the `psql` children, and fails the job on
a pin mismatch, a non-migrator identity, any `FAIL`, a missing dayB `PASS C14` / `INFO C14b` /
`INFO C14c` line, any `WARNING:` line from release-prechecks, or a non-zero `psql` exit (including d3). Before d3
the wrapper logs the session `SHOW search_path` (d3-owner-checks does not pin it). Before the first
check in every phase, a fixed **session guard** query (`SESSION_GUARD_SQL`) must return exactly one
row showing `is_superuser=off`, `arggon.check_ci` unset or empty (kit test mode off) and a read-only
session, or the run stops (exit 1) with fixed text. Each condition is computed in SQL as its own
boolean and the row must match the whole line
`session_guard|super_off=true|check_ci_empty=true|read_only=true|search_path_hex=<hex>` (no prefix
match; `search_path` is hex-encoded and decoded only for the log), so no setting value can spoof a
field (Reviewer G-1 on #1312, fixed in PR-2). It logs the session `search_path`; requiring an
exact value waits on Data confirming prod's value (`EXPECTED_SESSION_SEARCH_PATH`, TODO). The guard
and the `SHOW` run with `statement_timeout=120s` and `lock_timeout=2s`. The token and connection string are
never echoed. Both pins will be re-bumped to the final kit in a later commit after Security's
gate; the copies and pins in this PR are the current committed bytes.

### How Gonzalo queues it

The release plan (§7, accepted default G-5) runs on **three consecutive weekday mornings**,
07:30–09:00 ART: **Day A** (W1 + W2), **Day B** (W3) and **Day C** (the fill trigger, W4 and the
app deploy). Day B and Day C merge into one morning **only** if the B-0 PITR-clone rehearsal shows
W3 + W4 + the deploy clearly under 35 minutes (G-12); that merge is a decision taken from the
rehearsal evidence, never an assumption. On each of those mornings the dayB precheck runs **only
after W2**, and only with Gonzalo's explicit OK. This path lands on `dev` and reaches `master` with
the Day A promotion; it does not need a separate freeze exception.

1. On each morning, confirm Postgres is Ready after the 07:13 ART start (`az postgres flexible-server show -g ArggonStoresProd -s postgres-cl-arggonstores --query state`).
2. Queue a manual run of pipeline `Arggon.ArggonStores` on **`master`** at about **07:00 ART**
   (America/Buenos_Aires) on that morning's slot, so the CI stage (~11 min) can finish: Pipelines → Run pipeline →
   branch `master`. Tick **`releasePrechecksOnly`**. Set **`releasePrechecksPhase`** to
   **`dayB`** (or **`dayA`** for the Day A slot). Leave `migrateOnly`, `migrationDryRun`,
   `migrationsApplied` and the API rollout parameters at their defaults.
3. After Postgres is Ready, approve the `production` environment (check 2; 12 and 15 are
   automatic). Do not also approve a `migrateOnly` W3 run until this job has passed and
   go/no-go #1 is done: the exclusive lock would otherwise let W3 start as soon as G7 finishes
   (approval comes before the lock; see [lockBehavior: sequential (check 15)](#lockbehavior-sequential-check-15)).
4. In the `releasePrechecks` step log, treat a **dayB** run as **GO** only if all of these appear
   and the step exits 0 (the wrapper enforces the C14 lines; a missing column is not a PASS):
   - `PASS C02 running as migrator`
   - `PASS C14 no duplicate (Provider,ProviderPaymentId)`
   - `INFO C14b` (NULL `ProviderPaymentId` count)
   - `INFO C14c` (whether `UX_PaymentTransactions_Provider_ProviderPaymentId` is present)
   - `RELEASE PRECHECK dayB PASSED`
   - `d3-owner-checks` printed as non-strict (`d3-owner-checks: strict 0`) and exited 0
5. Any `FAIL`, a non-zero exit (including d3, which exits 3 on a FAIL), or a missing banner or
   required C14 line is **NO-GO for W3**. On dayA, require `PASS C02`, `RELEASE PRECHECK dayA PASSED`,
   and a 0 exit from non-strict `d3-owner-checks` (the D3/W2 entry gate).

### Next release phase matrix (2026-11-13, deferred dev → master promotion): 0 pending migrations

Evidence (tracker `task-next-release-post-1036-pins`): production was at
`20261110140000_RevokeNonAppDefinerExecute1291` (99 history rows) and the 2026-11-12b release
(PR #1344, master `603939a4e`, ADO run 1651 applied / run 1652 verified) applied the 4
forward-only migrations, so the prod head is now
`20261112151920_SeedMerchantAgreementDpaDraft3` with **103** `__EFMigrationsHistory` rows and
**0 pending migrations**. The next promotion (from master `29936182a`, the deployed base) therefore
runs **no waves and no Day A/B/C slots**:

| Phase | Queued for the next release? | Pin |
|---|---|---|
| `dayB-post` | **Yes — the only one.** Queue it AFTER the normal master deploy (`releasePrechecksOnly=true`) and approve it. | P01 re-pinned to `head=20261112151920_SeedMerchantAgreementDpaDraft3 rows=103` (103 = 99 + the 4 applied; method: count of non-Designer migration IDs through that head). `PINNED_POST_SHA` is `6c777f9a…` — Security must re-gate it: it is no longer the frozen 2135 byte copy. |
| `dayA`, `dayB`, `dayA-post` | No — 2026-11-12 wave matrix; their pins record already-executed waves (dayA head `20261024180000`, 45 rows). | unchanged (historical) |
| `dayB-validate` | No — its `dayB-preW3`/`dayB-postW3`/`dayC-run0` stages assert intermediate wave heads that do not exist in a 0-wave release; not re-derivable. | unchanged (historical) |
| `dayC-w3t-verify` | **Retired** — the #1036 bridge is dropped in production. SQL + pin archived as `scripts/db/dayc/archive/w3t-verify-1036-2026-11-12.{sql,sha256}` (file sha `76e2075b…`; bytes unchanged, the `.sha256` line still names the pre-archive path); no phase may assert the bridge present. | removed |

Queue-time pins for the deploy run: `EXPECTED_PENDING` empty (0 migrations; the pipeline's
pending-migrations gate logs 0) and `EXPECTED_LAST_APPLIED=20261112151920_SeedMerchantAgreementDpaDraft3`
(or the equivalent `applied:` line / G5 read-back). **Option B window:** `dayB-post` requires the
live option-B exception (header + the 30 L-lines); it is valid through `c_dayc_expiry`
**2026-11-26**, so the post-deploy `dayB-post` run must happen on or before that date, or Gonzalo
must extend option B / the D3 owner retirement (`task-1286-d3-definer-owner-retirement`) must land
first. Nothing in this section authorizes any production action: the promotion merge and the
deploy need Gonzalo's explicit OK.

### dayA-post (after W2, before W3)

`releasePrechecksPhase=dayA-post` is part of the **2026-11-12 wave matrix** (not queued for the
next 0-pending release; its 45-row pin is the record of that wave). It uses the same job, identity
(the migrator), environment checks and read-only session, but replaces `release-prechecks.sql` with the post-W2 hard stops of
RELEASE-PLAN L293/L233, in this order:

1. `scripts/db/release-postchecks.sql -v phase=dayA` (P05 covers G6/C04 owners after W2);
2. `scripts/db/grant-assertions.sql -v phase=dayA` (any MISSING or EXTRA row is a stop);
3. the logged `SHOW search_path`, then `d3-owner-checks.sql` non-strict, as in the other phases.

Both SQL files are byte copies of kit FINAL-KIT-SET-20261110-2135 (see
`scripts/db/README-release-checks.md`). The wrapper checks each copy against its `.sha256` pin
**and** a hard-coded 2135 sha before any token is fetched, so a pin-file edit (even with the SQL)
exits 2. No `-v admin_set_role`, no grants, no ad hoc SQL. Release-prechecks does not run in
dayA-post, and postchecks / grant-assertions never run in dayA or dayB.

**Expected WARNING.** A healthy Day A postchecks run prints exactly one WARNING, on purpose (M57 is
absent at Day A, so option B is inert; kit `sql/release-postchecks.sql:192`):

```
WARNING:  strict DEFINER EXECUTE: option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL
```

It is allowed only in the dayA-post postchecks output, as a whole line, **exactly once**. Zero,
two, any other WARNING, or the same line in grant-assertions or a dayA/dayB precheck is NO-GO.

**When and who.** Queue it about 30 minutes before its slot (about 07:50 for 08:20), on `master`
at the same release commit, with `releasePrechecksOnly=true` and `releasePrechecksPhase=dayA-post`
and every other parameter at its default. Its CI stage runs on the self-hosted agent while W2
runs; the job then waits at the `production` checks (2, 12, 15). Approve it only after the W2 run
has finished and W2's post-run checks have passed. Read [lockBehavior: sequential (check 15)](#lockbehavior-sequential-check-15)
before approving any release run: never approve W3 until this dayA-post run has **finished and is GO**.

**GO** only if the step exits 0 and the log shows the `Kit pin OK` lines for both files, then:
- `Session guard OK: is_superuser=off, arggon.check_ci unset/empty, read-only=on; session search_path=…`;
- ` pg_catalog, public, pg_temp` (the pinned search_path, once per file);
- `NOTICE:  INFO P00 phase=dayA user=github-actions-arggonstores now_utc=…`;
- `NOTICE:  PASS P01 head=20261024180000_AddAppDbRole rows=45 (expected rows: dayA 45, dayB 103 if prod history == master)`;
- `NOTICE:  PASS P05 all public objects owned by migrator`;
- `NOTICE:  RELEASE POSTCHECK dayA PASSED` and `Release postchecks dayA passed as github-actions-arggonstores`;
- the empty diff block (` what | kind | obj | col | priv `, its separator, `(0 rows)`) and `GRANT ASSERTIONS PASSED`, then `Grant assertions dayA passed as github-actions-arggonstores`;
- `d3-owner-checks passed (non-strict) as github-actions-arggonstores`.

Anything else (any `##vso[task.logissue type=error]… NO-GO before W3.`, exit 1, 2 or 3) is
**NO-GO before W3**. `rows=45` is 41 master rows plus W1 (3) and W2 (1); if the G7 precheck shows
a different master row count, Data and Security amend the pin before W2, never on the day.
Evidence is the ADO build id plus this step log.

### lockBehavior: sequential (check 15)

The pipeline sets top-level `lockBehavior: sequential` for the Exclusive lock on the `production`
environment (check 15). ADO's default, `runLatest`, cancels older runs waiting on the lock, which
could silently skip a waiting dayA-post if a W3 run were also waiting. With `sequential`:

- **(a) Approval comes before the lock.** ADO evaluates the environment approval (check 2)
  **before** the exclusive lock (check 15). An approved run that is waiting on the lock **starts
  by itself when the lock frees, whatever the previous run's result.** **Never approve the next run
  (dayA-post, and above all W3) until the previous run has FINISHED and is GO.** If W3 is approved
  while dayA-post is still waiting or running, W3 executes even after a dayA-post NO-GO.
- **(b) Every approved waiting run executes, in order, stale or duplicate ones included.** Under
  `runLatest` ADO would have cancelled them. **Cancel any queued run you no longer want before
  approving anything.** `check-run-commit.sh` only checks checkout == `BUILD_SOURCEVERSION`; it
  does **not** check that a run is on the release commit, so it won't stop a stale run.
- **(c) It covers the whole pipeline**, not only the release checks: normal master deploys and
  `migrateOnly` runs (W1, W2, W3, …) queue on the same lock the same way.

If this path is not on `master` in time, the plan's fallback is to re-run the M05 db-scripts
dry-run job just before W3, which covers C14 only, not the rest of G7.

### dayB-post (post-deploy hard stop: 2026-11-12 Day C after W4/M57, and the next release's post-deploy check)

**Next release (0 pending migrations):** this is the only release-check phase (see [Next release
phase matrix](#next-release-phase-matrix-2026-11-13-deferred-dev--master-promotion-0-pending-migrations))
and it is queued **after** the normal master deploy. Run the same checks, same baseline; item 3's
P01 pin is the next-release head `20261112151920` with 103 rows (the M57 head and 99 rows below are
the 2026-11-12 wave record).

This phase uses the same job, identity (the migrator), environment checks and read-only session as
dayA-post. Every check file is a pinned byte copy: the wrapper checks its `.sha256` pin **and** a
hard-coded content sha (`PINNED_*_SHA` in `scripts/deploy/run-release-prechecks.sh`) before any
token is fetched. Changing any `PINNED_*_SHA` needs a new Security gate. The wrapper's session
guard (one fixed query, as in every phase) also runs right before each Day C check call; a
superuser session, kit test mode or a non-read-only session is NO-GO, and search_path is only
logged. Each psql call logs a
fixed-format `psql call <file> rc=<n> elapsed_ms=<n>` line. No WARNING is allowed on any Day C
stream.

**`releasePrechecksPhase=dayB-post`** (RELEASE-PLAN L325 hard stop plus GA dayB), in this order:

1. `SHOW search_path`, then `scripts/db/grant-assertions.sql -v phase=dayB` (MISSING or EXTRA is a stop);
2. `SHOW search_path`, then `scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql` (byte copy
   of the gated #1294 head, sha `fa3c6c86…`), with `-v migrator` only and read-only,
   `statement_timeout=60s`, `lock_timeout=2s` and `search_path=pg_catalog,public,pg_temp` set at
   session level;
3. `SHOW search_path`, then `scripts/db/release-postchecks.sql -v phase=dayB` (P01 at the prod head —
   next release `20261112151920`, 103 rows; the 2026-11-12 wave ran at the M57 head, 99 rows — P07/P07x);
4. `scripts/db/dayc/validate-prechecks.sql` (the 2135 kit byte copy, no `-v`), which must print
   `PASS VB1c StoreId column present …` — the post-M28 form. This is the VB1c gate; it moved here
   from `dayC-w3t-verify` because between W3T and M27 the column exists but is not backfilled yet
   (2026-11-11 ADO 1571 false NO-GO). No d3-style baseline in this step.
5. `SHOW search_path`, then `scripts/db/d3-owner-checks.sql` non-strict (`-v migrator` and the wrapper
   constant `-v api_login`, `LC_MESSAGES=C`), compared with the committed baseline as a multiset:
   blank lines dropped, each of the 8 anchored patterns in
   `scripts/db/dayc/d3-owner-checks.dayB-post.shapes` matches exactly one line and is removed, and
   the sorted rest equals the sorted `scripts/db/dayc/d3-owner-checks.dayB-post.exact` (26 lines),
   34 non-blank lines in total. Stdout/stderr interleave does not matter.

The check-app-role and postchecks streams go through `scripts/deploy/lib/dayc-scan.sh`, a verbatim
port of the `dayc_scan()` function in the Day C fence below (`scripts/tests/dayc-scan-parity.test.sh`
keeps them byte-equal). Each of those streams must print the option B header once and **exactly the 30
unique option B L-lines**, each one of the fence's 30 exact lines. Fewer, more, a duplicate or a
near-miss is NO-GO.

**Only runner on prod.** `releasePrechecksPhase=dayB-post` is the **only** allowed runner of these
checks against prod. The Day C fence below runs the same
bytes and is for rehearsal or clone databases only; it is never run against prod. There is no manual
fallback: if a phase fails or is unavailable (cannot be queued, no agent, any non-zero exit), Day C
is **NO-GO** (see [Any NO-GO means STOP](#any-no-go-means-stop) below).

**Re-run after cutover (L330, 08:35–09:00).** Queue the same phase (`dayB-post`) again at the same
commit. It runs the same bytes and sha constants and compares d3 with the same committed baseline.
Nothing is fetched at run time and no code changes. GA, check-app-role and postchecks run again too,
and the L325 expectations still hold. Data diffs the two pipeline logs by hand as evidence. That
diff is not a gate.

**`releasePrechecksPhase=dayC-w3t-verify` is RETIRED (2026-11-13).** The #1036 bridge is dropped in
production (forward-only `20261111220000_DropPaymentTransactionStoreIdFillTrigger1036`, applied with
the 4 migrations on 2026-11-12), so the phase — which asserted the bridge present: W01 at the W3T
head with 68 rows, W02 trigger, W03 function body md5, W04 `"StoreId"` NULLable, exactly 13 NOTICEs
— would NO-GO every post-drop release. Its pinned SQL and pin are archived as
`scripts/db/dayc/archive/w3t-verify-1036-2026-11-12.{sql,sha256}` (file sha `76e2075b…`; the
renamed archive paths force a fresh, LF checkout of the pinned bytes), its wrapper constants and
phase are gone, and it
is removed from the pipeline parameter, `check-run-parameters.sh` and the hermetic tests. **No
remaining release phase asserts the bridge present.** VB1c runs in `dayB-post` (`PASS VB1c`
required), where it already ran after W4/M27/M28.

Queue `dayB-post` like dayA-post (`releasePrechecksOnly=true`, the phase, every other parameter at
its default, `master`, the release commit). The next release queues it once, after the deploy.

#### Day C approval rules

Approval comes before the lock, so a queued run must never be approved early; see
[lockBehavior: sequential (check 15)](#lockbehavior-sequential-check-15).

- **2026-11-12 wave record:** never approve the W4 stage until `dayC-w3t-verify` had passed (rc 0
  at the W3T head); the phase is retired for later releases (the bridge is dropped).
- **Never approve the Day C app deploy (~07:58) until the `dayB-post` run at M57 is GO.** Re-run
  `dayB-post` after cutover (L330, above). That run also includes `validate-prechecks`/VB1c (must be
  `PASS`), so it is the post-W4 VB1c gate as well as P08/grant-assertions/check-app-role/d3.
- **Next release (0 pending migrations):** approve the production deploy through the normal
  checks (2, 12, 15), then queue `dayB-post` and approve it; its P01 must be the next-release pin
  (`20261112151920`, 103 rows) and the run must be on/before `c_dayc_expiry` 2026-11-26 (option B).

#### Any NO-GO means STOP

Any NO-GO from `dayB-post` means **STOP: Day C is NO-GO**. Escalate to Data and
Security. This includes a pipeline-only failure (the phase cannot be queued, has no agent, or exits
non-zero for a reason outside the checks) and d3 baseline drift or an L-line count failure, even when
the L325 lines look fine. **No same-day edits:** the baselines, pins, `PINNED_*_SHA` constants, check
files and the wrapper are not changed on the day. The post-W4 `validate-prechecks`/VB1c step in
`dayB-post` is part of this STOP rule too. For the next release (0 pending migrations) the same STOP
rule applies to its post-deploy `dayB-post` run: STOP, fix, re-queue; no same-day pin edits.

### dayB-validate (Day B before W3, Day B VB1 slot after W3, Day C run 0)

**`releasePrechecksPhase=dayB-validate`** is part of the **2026-11-12 wave matrix** (not queued for
the next 0-pending release: its stages assert intermediate wave heads that do not exist there). It
needs **`validateStage`**: `dayB-preW3` (07:35, before W3, L307), `dayB-postW3` (VB1 slot after W3,
L312) or `dayC-run0` (Day C, before the W3T slot). The parameter
defaults to the placeholder `notSet`, and dayB-validate refuses it (exit 2, before any token is
fetched), so pick the stage on every queue. Any other phase, and any deploy or migrateOnly run,
refuses a stage other than `notSet`. The stage reaches the wrapper only as a literal argument
(`--validate-stage <stage>`). It never changes what runs. It must match the live migration
history exactly:

| validateStage | Required `head\|<MigrationId>\|rows\|<n>` from `public."__EFMigrationsHistory"` |
|---|---|
| `dayB-preW3` | `head\|20261024180000_AddAppDbRole\|rows\|45` (the W2 head) |
| `dayB-postW3` | `head\|20261103140000_AddWebhookEventsPlatformProviderReferenceUnique\|rows\|67` (the W3 target) |
| `dayC-run0` | the same W3 target line (this also proves W3T `20261103180000` and W4/M57 are absent) |

The whole line must match exactly: no prefix match, and no missing or extra row. Anything else,
including a missing table or a query error, is NO-GO with `validateStage does not match migration
head`. A partial W3 (the CIC migrations M05/M12/M13/M18/M25/M26 and M23's VALIDATE are
non-transactional) shows up as a mid-W3 head and is refused. The ids and row counts are wrapper
constants. The counts are inferred from master = 41 history rows. If Day A's G7 C03 does not show
41, they are re-pinned through a gate together with #1312's P01.

Before the head check, the wrapper runs the **R-D8 / G-8 hard gate** (Data condition 5): the pinned,
read-only `scripts/db/dayc/rd8-catalog-preview.sql` counts the catalog rows created between the Day A
wave and Day B, i.e. the rows still at the `AddCatalogOwnership` default that a re-run of
`AddCatalogOwnership.BackfillSql` as the migrator would now store-own (the single-active-linker rule
for products; all active products store-owned by one store for categories). On `dayB-preW3` a count
greater than 0 is **NO-GO** with a fixed text, before the history-head check and before any
go/no-go #1: re-run the backfill as the migrator, then re-run the phase. On `dayB-postW3` and
`dayC-run0` the count is **INFO only**: the rows never produce a GO/NO-GO verdict (a non-zero count
emits the single `SucceededWithIssues` notification) and the run stays GO.

After the head check: `scripts/db/dayc/validate-prechecks.sql`, which must print `INFO VB1c
PaymentTransactions.StoreId not created yet …` in every stage. Then `scripts/db/d3-owner-checks.sql`,
with the same arguments as in dayB-post, is judged **only on S02 and S05**. Each must match its
pinned pattern in `d3-owner-checks.dayB-post.shapes` exactly once. Otherwise the run stops with
`d3 S02/S05 pin mismatch; STOP, escalate to Data and Security`.

As on Day C, the pipeline phase is the **only** allowed runner of these checks against prod; there
is no manual fallback. Any dayB-validate NO-GO (including a pipeline-only failure) means **STOP**:
escalate to Data and Security. No same-day edits to the constants, pins or check files.

#### Day B approval rules

Approval comes before the lock, so a queued run must never be approved early; see
[lockBehavior: sequential (check 15)](#lockbehavior-sequential-check-15).

- **Never approve W3 until `dayB-preW3` is GO** (rc 0 at the W2 head, R-D8 preview 0).
- **Never approve the next Day B wave after the VB1 slot (the fill-trigger run / W4, per the Day B
  queue order) until `dayB-postW3` is GO.**
- **Never approve W3T until `dayC-run0` is GO.**

## If the migration step fails

The deploy stops; the running app is untouched. Read the step log (the connection string is
masked), drop any INVALID index left behind, fix the cause, and re-run the pipeline (a new
process). Do not tick `migrationsApplied` to skip a failing migration.

**A partly applied wave (migrate-only target run)** is a reviewed manual step: fix the cause, get
the fix reviewed (and Gonzalo's OK for the re-run), then re-run with the **same**
`migrationTarget`. Never retarget forward to get past it. The pending-list gate accepts the
resume: prod's last applied may sit anywhere from the wave start up to (not including) the
target, as long as what's pending is exactly the rest of the release list; the log says
`Resuming a partly applied wave`. A target already applied is refused (nothing to do), and a
last applied before the wave start is still a skipped wave (exit 2).

Once the resumed wave completes, run that wave's checks again from the release plan's `sql/`
folder, **even if they already ran before the failed attempt** (a failed `CREATE INDEX
CONCURRENTLY` can leave INVALID indexes or locks, C07/C08): after W2, `sql/grant-assertions.sql
-v phase=dayA`; after W4, `sql/grant-assertions.sql -v phase=dayB` (both hard stops, any
MISSING/EXTRA row = stop); and before W3, `sql/validate-prechecks.sql` (zero violations; at the W3
head VB1c is the "not created yet" INFO form). Do **not** run validate-prechecks before W4: W3T
leaves the `StoreId` column present but unbackfilled, so the post-M28 VB1c form only runs in the
pipeline's `dayB-post` after W4/M28. Only then take that wave's go/no-go.

## Rollback

EF migrations are applied forward only; the deploy never runs `Down` migrations.

- Roll back the app by redeploying the previous revision: re-run the pipeline for the
  previous master commit (its bundle is a no-op because the schema is already newer), or
  in Azure switch the `api` Container App traffic back to the previous revision.
- This only works because **migrations must stay backward compatible** (additive: new
  nullable columns/tables/indexes; drop or rename only in a later release once no running
  version uses them). The old app version also runs against the new schema during every
  rollout.
- A destructive schema rollback is a restore from backup (point-in-time restore), needs
  Gonzalo's explicit OK, and loses writes made after the restore point.

## #974 Monotributo tripwire audit history

`Down` of `20261109202237_AddMonotributoTripwireAudits974` raises Postgres `55000` when `MonotributoTripwireAudits` still has rows. The deploy itself never runs `Down`; this only matters if an operator tries a schema rollback of that migration in production.

The preferred path is an app-only rollback: keep the migration and roll back only the app (see [Rollback](#rollback)). Redeploy the previous revision. The table stays in place. Set `Billing:MonotributoTripwireEnabled=false` so the sweep does not keep writing.

**Rollback order against #1266's 55000 guard:** a tripwire `Down` first has to roll back later migrations that chain after it. EF Downs `20261110013000_BackfillLegacyReceiverCuitMissingHooks1259` (#1259; a documented no-op that does not demote Status 3) and then `20261110002435_AddStoreReceptorProfile974` (#1266), which raises Postgres `55000` once any Status 3 hook exists (including rows the #1259 backfill moved) or any `CondicionIvaReceptorId` snapshot is non-null. That fails safe. Do not write manual SQL to move Status 3 back to Failed in order to unguard #1266. See the #1266 and #1259 sections below.

If you must run `Down` after rows exist, do it as the migration owner, in this order:

1. Set `Billing:MonotributoTripwireEnabled=false`
2. Export the rows (for example `\copy public."MonotributoTripwireAudits" to 'monotributo-tripwire-audits.csv' csv header` as the owner role)
3. `ALTER TABLE "MonotributoTripwireAudits" DISABLE TRIGGER "trg_MonotributoTripwireAudits_append_only"` as the owner
4. `DELETE FROM public."MonotributoTripwireAudits"`
5. Run `Down`
6. Re-enable the trigger if the table remains

Do not drop the table by hand. Gonzalo's explicit OK is required for any destructive history loss.

## #974 Receptor profile and invoice snapshot

`Down` of `20261110002435_AddStoreReceptorProfile974` raises Postgres `55000` when any `SubscriptionInvoiceHooks` row has `Status = 3` (NeedsReceptor) or any `PlatformSubscriptionInvoices.CondicionIvaReceptorId` is non-null. The deploy itself never runs `Down`; this only matters if an operator tries a schema rollback of that migration.

Once any Status 3 hook or any non-null `CondicionIvaReceptorId` snapshot exists, `Down` of this migration is **not supported**. Out-of-window NeedsReceptor hooks now have a **flag-gated** ops path out of Status 3 (`task-1266-needsreceptor-out-of-window-ops`): a PlatformAdmin audited re-date inside the window re-queues the hook to Pending (a later flag-gated worker tick issues it in automated mode), or a two-person-approved audited close marks it `NotInvoiceable` (Status 4, terminal) — see [`platform-invoice-parked-hooks.md`](platform-invoice-parked-hooks.md). Both flags stay off (`Billing:PlatformInvoicingEnabled`, `Billing:PlatformInvoiceOpsEnabled`), so the rollback rule below still holds. `CondicionIvaReceptorId` is a fiscal invoice snapshot (`arggon_app` is denied UPDATE on it). Do not finish a "manual review" or `UPDATE` those snapshots to NULL in order to force Down. The only options are:

1. An app-only rollback: keep the migration and roll back only the app (see [Rollback](#rollback)). Redeploy the previous revision. The columns, Status 3 rows, and invoice snapshots stay in place.
2. A point-in-time restore, only with Gonzalo's explicit OK. That is a destructive schema rollback and loses writes made after the restore point. Any Factura C, CAE, QR or XML authorized after the restore point would disappear from our books while still being authorized at ARCA. Re-issuing those comprobantes could hit error 10016 or reuse comprobante numbers. A PITR MUST be followed by a re-sync from ARCA (FECompConsultar) before issuing resumes.

If Down is ever run on a database that has no Status 3 hooks and no invoice snapshots (the empty Up/Down/Up case), receptor profile columns on `Stores` (CUIT/DNI, name, condition, version) are still dropped and that PII cannot be restored from this migration.

A later data-only migration, `20261110013000_BackfillLegacyReceiverCuitMissingHooks1259` (#1259), can create Status 3 rows. Its Down is a documented no-op (it does not demote Status 3), so this 55000 guard still holds. See the #1259 section below.

### #1266 parked-hook ops resolution migration

`Down` of `20261112002853_AddNeedsReceptorOpsResolution1266` (the additive `InvoiceDateOverride` column + partial `Status = 3` index) raises Postgres `55000` once any `SubscriptionInvoiceHooks` row has `Status = 4` (`NotInvoiceable`) or a non-null `InvoiceDateOverride`, because rolling back would erase the audited ops resolution history. EF rolls this newer migration back first; the #1266 receptor `55000` guard above still applies afterwards. Keep the migration and roll back only the app (see [Rollback](#rollback)); a point-in-time restore needs Gonzalo's explicit OK with the same FECompConsultar re-sync caveat.

## #974 / #1259 Legacy Failed + RECEIVER_CUIT_MISSING hook backfill

`20261110013000_BackfillLegacyReceiverCuitMissingHooks1259` is a data-only migration (no model change). Up creates `public.backfill_legacy_receiver_cuit_missing_hooks_1259(p_store_id uuid DEFAULT NULL)`, calls it once with `NULL` so every store is processed, then **drops the procedure**. Each `UPDATE` is scoped by hook `Id` + `StoreId`. Eligible rows are `Status = 2` (Failed) and `LastErrorCode = RECEIVER_CUIT_MISSING`, with no `FiscalDocumentId` and no linked `PlatformSubscriptionInvoices` row (that also covers a reserved `CbteNro` or a CAE). Each moved row gets one `PlatformAudits` record (`Action = billing.hook.legacy-needs-receptor-backfill`, actor `migration-1259-legacy-needs-receptor` / `arggonstores-migration`, reason `legacy RECEIVER_CUIT_MISSING backfill Failed→NeedsReceptor`, store and hook ids in jsonb, no CUIT/DNI/name). Re-applying Up is a no-op for already-moved rows (Status is already 3, so no second audit).

**Down is a documented no-op:** it must not `UPDATE` hook `Status`. It may `DROP PROCEDURE IF EXISTS` (already dropped at the end of Up). Backfill-moved hooks stay Status 3, and so do product-path NeedsReceptor hooks. `PlatformAudits` is append-only; Down does not delete the backfill audit rows. The deploy itself never runs `Down`.

**Rollback order against #1266's 55000 guard:** EF rolls back `20261110013000` first, then `20261110002435_AddStoreReceptorProfile974` (#1266). Because this Down does not demote Status 3, Down of #1266 still sees those rows (and any product-path NeedsReceptor hooks or `CondicionIvaReceptorId` snapshots) and raises Postgres `55000`. This backfill cannot unguard #1266. Do not write manual SQL to move Status 3 back to Failed in order to force Down.

A rollback past this migration is **app-only** (keep the migration and roll back only the app; see [Rollback](#rollback)), or a point-in-time restore only with Gonzalo's explicit OK (same PITR constraints as the #1266 section, including the FECompConsultar re-sync before issuing resumes).

**Interim for Failed hooks that are not this backfill** (`ISSUER_NOT_CONFIGURED`, `CHARGE_NOT_FOUND`, `GATEWAY_NOT_CONFIGURED`): leave them Failed. Run no manual SQL (unaudited, and it bypasses `RunAs`). There is no runtime requeue hatch in this change. Do not sign `Billing:PlatformInvoicingEnabled` on until a follow-up ops-gated hatch exists (a follow-up PM will file), or accept that those rows stay Failed until it does. `RECEIVER_CUIT_MISSING` is not part of this interim: the product path is Pending → NeedsReceptor, and this migration is the one-shot move for legacy Failed rows.

This backfill does not change flags. `Billing:PlatformInvoicingEnabled` and the receptor flags stay off until separately signed.

## #1291 step 1: non-app EXECUTE on the DEFINER helpers (M57)

> **Historical record (2026-11-12).** M57 is applied to production; the fence below documents the
> frozen kit FINAL-KIT-SET-20261110-2054 used on Day C 2026-11-12 and is rehearsal/clone-only. The
> next release does **not** use it: prod is at `20261112151920` with 0 pending migrations, and its
> post-deploy `dayB-post` runs the repo `scripts/db/release-postchecks.sql` whose `dayB` phase
> expects `20261112151920_SeedMerchantAgreementDpaDraft3` (103 rows; `PINNED_POST_SHA` `6c777f9a…`,
> re-gated by Security). The old `51001fc6…` bytes describe the frozen kit only.

`20261110140000_RevokeNonAppDefinerExecute1291` (D3, last in W4, Day C) runs as the migrator, which owns the 10 SECURITY DEFINER helpers and is the `defaclrole`. Root cause: the D1 owner transfer (2026-10-27) set `ALTER DEFAULT PRIVILEGES FOR ROLE <migrator> IN SCHEMA public GRANT EXECUTE ON FUNCTIONS TO <api login>`, so every function the migrator created, the helpers included, got a direct EXECUTE entry for the API login.

- **Up:** for exactly the 10 helpers (by regprocedure), revokes EXECUTE from every grantee except the owner and `arggon_app`, PUBLIC included (grantees from `aclexplode(proacl)`, no role name hardcoded); then `ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER … REVOKE EXECUTE ON FUNCTIONS` from every non-`arggon_app` grantee in `pg_default_acl` (functions only). One NOTICE per revoke. An ACL entry the owner can't revoke (another grantor) fails the migration; it rolls back.
- **Effective-only paths** (`has_function_privilege` true with no ACL entry, e.g. inherited through `azure_pg_admin` on Azure Flexible Server, or a member of `arggon_app`) can't be revoked by a migration: one WARNING per role and function naming the path (`membership inherit chain a -> b -> owner`, `role-admin/CREATEROLE` or `unknown`), plus a summary NOTICE. Leftover direct or PUBLIC entries on the 10, and leftover function default-ACL entries for a non-`arggon_app` grantee, always raise (fail closed).
- **PostgreSQL 16+:** the inherit-chain walk reads `pg_auth_members.inherit_option`, which exists only on PG16+. Prod is PostgreSQL 16 (the rehearsal clone restored from prod reports 16.15).
- **Precondition, export hook:** the Engineer's best-effort export marker must ship **before or with** M57. The merchant export always succeeds; a failure to write the `purge_state_mark_export_completed` marker logs an Error and increments a meter, and a missing marker means "not exported" for the purge gate. Without it, a 42501 on the marker would fail the Manager's export once the API login loses EXECUTE.
- **Hard stop right after M57 (Day C, same go/no-go):** on prod this runs **only** as the pipeline phase `releasePrechecksPhase=dayB-post`; a failed or unavailable phase is Day C **NO-GO**, with no manual fallback. The kit fence below documents the same checks and runs only on rehearsal or clone databases, never against prod. It runs **check-app-role** and **P07/P07x** from the kit's pinned, sha256-verified copy of the gated #1294 head (`rehearsal/check-app-role@<first 8 of the pinned commit>-strict-followup.sql` and the kit's `sql/release-postchecks.sql`). The gated Day C set publishes both: `sql/optb-pin.sha256` for check-app-role (exactly two lines; `sql/sync-optb-constants.sh --check` verifies that pin and that the three option-B constants in `release-postchecks.sql` match the pinned copy — it does not hash the postchecks file itself), and a separate `sql/release-postchecks.sha256` (GNU `sha256sum` format, exactly one line `<sha256>  sql/release-postchecks.sql`, published at kit regen after the expiry commit, in the Security-gated Day C set). Immediately before the 07:50 step (RELEASE-PLAN.md W4 07:50 hard stop), from the kit root, `sql/sync-optb-constants.sh --check` and the postchecks pin check below must both pass; log both outputs and line 1 of `sql/optb-pin.sha256`. The check is three steps. (1) The Security-gated Day C set records the sha256 of both `sql/release-postchecks.sha256` and `sql/optb-pin.sha256` (or their exact contents). Those recorded values come from Security's gated review (posted outside the kit), never from a value on the kit disk. The fence's first check compares both files to hard-coded `EXPECT_OPTB_PIN_SHA` and `EXPECT_POSTCHECKS_SHA` (filled at the re-pin from Security's final Day C set-gate PASS, [comment 6782877373](https://github.com/Arggon/ArggonStores/pull/1297#issuecomment-6782877373): `EXPECT_OPTB_PIN_SHA` = `824482ed5fdee80148bded2cd118a0602bbdbe133e631e2a88d4c65ab37f486c`, `EXPECT_POSTCHECKS_SHA` = `e2b9d9a76f7fb3d4a8c28190cecffe232d52504eac01c0cb0ee55f5a1364ecbc` — the sha256 of the pin file `sql/release-postchecks.sha256`, not of `release-postchecks.sql` `51001fc6…`; never from a value on the kit disk. These values hold only for the frozen kit FINAL-KIT-SET-20261110-2054: any change to the postchecks SQL, the optb pin, the pinned check-app-role copy or the sync script voids them and needs a new set gate. Values in any earlier comment, including 6778838334, are not usable.). It STOPs if either is unfilled (still the placeholder, or not exactly 64 hex) or does not match `sha256sum` of the file. This whole-file sha comparison already covers a second line or a swapped path. "Published in the gated set" without this compare is not a pin. (2) Then, from the kit root, run the fail-closed one-liner below (never `--ignore-missing`). It refuses a symlinked `sql/` directory (`test ! -L sql`) and refuses symlinks on `sql/release-postchecks.sha256`, `sql/release-postchecks.sql` and `sql/optb-pin.sha256`. The sha file and `sql/optb-pin.sha256` must exist as readable, non-empty regular files (`test -f`, `test -r`, `test -s`) before the `! grep -qF` checks — otherwise grep's exit 2 (missing/unreadable/directory) would be treated as success. `sql/release-postchecks.sql` must exist as a readable regular file (`test -f`, `test -r`). The sha file must be exactly one line whose path field is exactly `sql/release-postchecks.sql` (no other path, no `..`); the exact-path regex escapes the dot (`sql/release-postchecks\.sql$`). It rejects the full superseded hashes with fixed-string matches (`grep -qF`): postchecks `61dca2a8c4b47f4c001c94d667ac706891e5c15b7995d40d0c960d4b1524aec6`, `389ccf060f3aef0e01970c60fb34d18ad2625164a529f40a7d64b5b4a1c991b3`, `78f4c28a8ed1e7e88c993c433427e62d4852e62a195dba6bb520c11610e6992a`, `fbc117df6006124441dad776c9663182e5b73b64aa179e19b83818d91104ce87` (briefly the live kit `release-postchecks.sql` at about 17:55 ART; Reviewer [5849796025](https://github.com/Arggon/ArggonStores/pull/1297#pullrequestreview-5849796025)) and `bf3e6fb085e5e9632edbc91219af27d19de439c0c6969624508441260fe707ab` (superseded by the post-#1301 regen `51001fc6…`, 19:51 ART; `51001fc6` is final only if Security's Day C set gate names it), and in `sql/optb-pin.sha256` the superseded pin hashes, the full 40-char commit `1895e2eaef93250e404ee67ebed345634d1ddbd7` and the full pinned-file sha `30c12005d0ef4f6834fd810562aa5db40fcf04521917487b3435a39cb66fb709`. The Day C pin is `3e4ad07a` (same blob `fa3c6c86…` as the earlier Security-gated `3be1c510`; `c_dayc_expiry` is `2026-11-26`); the `1895e2ea` pin is superseded and is not for Day C. Any other content or a nonzero exit is **STOP**. Log the output (the block sets `umask 077` and refuses a symlinked log before the writable check `: >> "$log"`; it is run under `tee -a` with `PIPESTATUS[0]` and `[1]` checked, or `script -e -c`, so exit 1 keeps the log; a bare `cmd | tee log` would mask the exit code). `CONN` must be exported; an empty or unset `CONN` is `STOP: CONN empty` and must not fall back to the libpq `PG*` environment. Keep this explicit one-line / exact-path / full-hash / symlink / exists-and-readable check: GNU coreutils `--strict` fails improper lines, but a second valid line, a different path (including `..`), or a symlink to identical content can still exit 0, so `sha256sum --strict -c` alone is not enough. An empty, missing, unreadable, directory or placeholder file is **STOP**. (3) After the guard passes, run `psql` of that exact path, with `-v phase=dayB` (the kit's post-W4/M57 phase: `release-postchecks.sql` only accepts `dayA`/`dayB`; the frozen kit's `dayB` expects `20261110140000_RevokeNonAppDefinerExecute1291`, while the next-release repo copy expects `20261112151920_SeedMerchantAgreementDpaDraft3` — Security's re-gate covers the new `PINNED_POST_SHA`). `psql` is **not** inside the pin-check braces: `{ guard && sha256sum --strict -c "$f"; } || { echo "STOP: pin check failed" >&2; exit 1; }`. After the guard, the fence runs the pinned check-app-role (`rehearsal/check-app-role@…-strict-followup.sql`, sha verified against `sql/optb-pin.sha256` line 2 with the same `test ! -L`/`-f`/`-r`/`-s` and `sha256sum --strict -c` of that line; a failure prints `STOP: check-app-role pin check failed`) and then `psql … -v phase=dayB` of `sql/release-postchecks.sql`. Before each check psql it logs that file's sha256 and the session's `SHOW search_path` (one `psql -X -At -c 'SHOW search_path'` on the same `$CONN`; Security P3-7: each kit check file then pins `pg_catalog, public, pg_temp` with `pg_catalog.set_config` before `BEGIN` and logs `SHOW search_path` again). It captures both outputs and does **not** `psql || exit` before the scan: at the gated #1294 head, an expired, M57-absent or inert option-B exception raises WARNING/NOTICE and can still exit 0 when there is no admin path. The fence scans each stream regardless of the psql exit code (Security P2-1, [comment 6778838334](https://github.com/Arggon/ArggonStores/pull/1294#issuecomment-6778838334)). **STOP** if a stream contains `option B exception EXPIRED`, `requires M57 in __EFMigrationsHistory (absent)`, or `option B exception inert`. It positively requires the header `option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291)`, and every `option B L… accepted` line, after the prefix strip, must be one of the 30 exact lines (3 per helper; `grep -Fx`): L1 `"api_identity-zte5gyclyjcfe"` on the exact h10 signature via `INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin`, L2 `"db_scripts_identity-zte5gyclyjcfe"` on the exact h10 signature via `INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin`, or L3 `azure_pg_admin` on the exact h10 signature via `platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app)`, each ending `(expires c_dayc_expiry 2026-11-26)`; any other such accepted line is **STOP**. A Day C output line that names `github-actions-arggonstores` is **STOP** unless it matches a whole-line allowlist scoped to that stream (`grep -Exq` or `grep -Fx`, with the Architect `psql_pre`; Security P2-A / P2-M1 / P3-16 / P3-17): on the postchecks (P07) stream, kit P00 (`INFO P00 phase=dayB user=github-actions-arggonstores …`), kit P06m (`INFO P06m member=github-actions-arggonstores admin=t inherit=f set=f …`), or one of the 10 exact `PASS P07 public.<helper>(<exact args>) owner=github-actions-arggonstores …` whole lines (`grep -Fx`; kit `sql/release-postchecks.sql` L151 format, signatures L390–L399); on the check-app-role stream, L1500 (`app role check passed: … the named migrator's admin-only membership ("github-actions-arggonstores")`) or one of the 11 exact R-D2 notice lines (10 L1029 lines with `oidvectortypes` args, e.g. `public.purge_state_transition(uuid, text, text, text, uuid)`, plus L1495; `grep -Fx`; real-psql M57 capture). A `PASS P07 … owner=` or R-D2 line for a non-helper or a near-miss signature is **STOP**. A cross-stream hit (L1500 on P07, or P00/P06m on check-app-role) is **STOP**. `fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc` is **STOP** on any line (no allowlist for the OID). The same output gate applies to P07x (the frozen kit already emits these strings). Scan temp files are removed by an `EXIT` trap. A later nonzero psql rc prints `STOP: check-app-role failed` or `STOP: postchecks (P07) failed`. `psql` is reachable only after the guard passes. Each wrapper must abort the session; reading `$?` by eye is not enough. `$CONN` is a placeholder and must be exported (`export CONN=…`); never put a secret in this command.

```bash
# From the kit root. $CONN is a placeholder; never put a secret in this command.
# export CONN=… — must be exported: the quoted heredoc is expanded by the child bash.
# An empty CONN would let psql fall back to the libpq PG* env vars; the guard
# tests -n "$CONN" and STOPs if empty (`STOP: CONN empty`).
# -v phase=dayB is the kit's post-W4/M57 phase (Day C after M57): release-postchecks.sql
# only accepts dayA/dayB, and dayB expects 20261110140000_RevokeNonAppDefinerExecute1291.
# Run under tee (or script -e -c) so exit 1 keeps the log. A bare `cmd | tee log`
# masks the exit code. Check PIPESTATUS[0] and [1]; log writable first.
# EXPECT_* are filled from Security's final Day C set-gate PASS (#1297 comment
# 6782877373, posted outside the kit), never from a value on the kit disk.
# P2-1 / P2-A (Security comments 6778838334, 6779595926; Lead/Reviewer
# 5849796025 / 5849724206): after the pin guard, run the pinned
# check-app-role through the same wrapper (pin/sha of optb-pin line 2, tee,
# PIPESTATUS). Scan check-app-role and P07x/postchecks output regardless of
# the psql exit code. Do not `psql || exit` before the scan: an expired /
# M57-absent / inert exception can WARN and still exit 0. The same output
# gate applies to P07x (the frozen kit already emits these strings).
# A line naming github-actions-arggonstores must match a whole-line
# allowlist scoped to the stream (grep -Exq / grep -Fx; Architect
# psql_pre). postchecks (P07): P00, P06m, or one of the 10 exact PASS
# P07 owner= whole lines (kit L151 / L390-L399). check-app-role: L1500
# or one of the 11 exact R-D2 notice lines (10 L1029 with oidvectortypes
# args plus L1495). A cross-stream hit is STOP. Every option B L<n>
# accepted line must be one of the 30 exact lines (3 per helper; exact
# role, signature and via path, ending '(expires c_dayc_expiry
# 2026-11-26)'; grep -Fx). fc7e6736 is STOP on any line (no allowlist
# for the OID). EXPECT_* come only from Security's final Day C set-gate
# comment 6782877373, never from 6778838334.
# Security P3-7: log sha256 of each check file and one
# `psql -X -At -c 'SHOW search_path'` on the same $CONN before each
# check psql. The kit check file then pins search_path and logs it again.
# Superseded postchecks hashes include 61dca2a8, 389ccf06, 78f4c28a,
# fbc117df (briefly the live release-postchecks.sql at about 17:55 ART)
# and bf3e6fb0 (superseded by the post-#1301 regen 51001fc6, 19:51 ART;
# 51001fc6 is final only if Security's Day C set gate names it). Re-pin
# rule: remove the final sha from this list if present (51001fc6 was not).
log=dayc-0750-postchecks.log
umask 077
test ! -L "$log" || { echo "STOP: log is a symlink" >&2; exit 1; }
: >> "$log" || { echo "STOP: cannot write $log" >&2; exit 1; }
bash -euo pipefail <<'EOF' 2>&1 | tee -a "$log"
# Filled at the re-pin from Security's final Day C set-gate PASS, #1297
# comment 6782877373 (posted outside the kit). EXPECT_POSTCHECKS_SHA is the
# sha256 of the pin file sql/release-postchecks.sha256, not of the .sql (51001fc6).
EXPECT_OPTB_PIN_SHA=824482ed5fdee80148bded2cd118a0602bbdbe133e631e2a88d4c65ab37f486c
EXPECT_POSTCHECKS_SHA=e2b9d9a76f7fb3d4a8c28190cecffe232d52504eac01c0cb0ee55f5a1364ecbc
echo "$EXPECT_OPTB_PIN_SHA" | grep -Eq '^[0-9a-f]{64}$' || { echo "STOP: EXPECT_OPTB_PIN_SHA unfilled or not 64 hex" >&2; exit 1; }
echo "$EXPECT_POSTCHECKS_SHA" | grep -Eq '^[0-9a-f]{64}$' || { echo "STOP: EXPECT_POSTCHECKS_SHA unfilled or not 64 hex" >&2; exit 1; }
got=$(sha256sum sql/optb-pin.sha256 sql/release-postchecks.sha256) || { echo "STOP: cannot hash pin files" >&2; exit 1; }
printf '%s\n' "$got"
got_optb=$(printf '%s\n' "$got" | awk '/sql\/optb-pin\.sha256$/{print $1}')
got_post=$(printf '%s\n' "$got" | awk '/sql\/release-postchecks\.sha256$/{print $1}')
[ -n "$got_optb" ] && [ "$got_optb" = "$EXPECT_OPTB_PIN_SHA" ] || { echo "STOP: sql/optb-pin.sha256 does not match EXPECT_OPTB_PIN_SHA" >&2; exit 1; }
[ -n "$got_post" ] && [ "$got_post" = "$EXPECT_POSTCHECKS_SHA" ] || { echo "STOP: sql/release-postchecks.sha256 does not match EXPECT_POSTCHECKS_SHA" >&2; exit 1; }
f=sql/release-postchecks.sha256
test -n "${CONN-}" || { echo "STOP: CONN empty" >&2; exit 1; }
{ test ! -L sql && test ! -L "$f" && test -f "$f" && test -r "$f" && test -s "$f" && test ! -L sql/release-postchecks.sql && test -f sql/release-postchecks.sql && test -r sql/release-postchecks.sql && test ! -L sql/optb-pin.sha256 && test -f sql/optb-pin.sha256 && test -r sql/optb-pin.sha256 && test -s sql/optb-pin.sha256 && [ "$(grep -c ^ "$f")" = 1 ] && grep -Eq '^[0-9a-f]{64}  sql/release-postchecks\.sql$' "$f" && ! grep -qF 61dca2a8c4b47f4c001c94d667ac706891e5c15b7995d40d0c960d4b1524aec6 "$f" && ! grep -qF 389ccf060f3aef0e01970c60fb34d18ad2625164a529f40a7d64b5b4a1c991b3 "$f" && ! grep -qF 78f4c28a8ed1e7e88c993c433427e62d4852e62a195dba6bb520c11610e6992a "$f" && ! grep -qF fbc117df6006124441dad776c9663182e5b73b64aa179e19b83818d91104ce87 "$f" && ! grep -qF bf3e6fb085e5e9632edbc91219af27d19de439c0c6969624508441260fe707ab "$f" && ! grep -qF 1895e2eaef93250e404ee67ebed345634d1ddbd7 sql/optb-pin.sha256 && ! grep -qF 30c12005d0ef4f6834fd810562aa5db40fcf04521917487b3435a39cb66fb709 sql/optb-pin.sha256 && sha256sum --strict -c "$f"; } || { echo "STOP: pin check failed" >&2; exit 1; }
# Pinned check-app-role: same pin/sha wrapper as the other pinned checks.
rolepin=$(awk 'NR==2' sql/optb-pin.sha256) || { echo "STOP: check-app-role pin check failed" >&2; exit 1; }
printf '%s\n' "$rolepin" | grep -Eq '^[0-9a-f]{64}  rehearsal/check-app-role@[0-9a-f]{8}-strict-followup\.sql$' || { echo "STOP: check-app-role pin check failed" >&2; exit 1; }
rolef=${rolepin#*  }
{ test ! -L rehearsal && test ! -L "$rolef" && test -f "$rolef" && test -r "$rolef" && test -s "$rolef" && [ "$(grep -c ^ sql/optb-pin.sha256)" = 2 ] && printf '%s\n' "$rolepin" | sha256sum --strict -c; } || { echo "STOP: check-app-role pin check failed" >&2; exit 1; }
dayc_scan() {
  # Security P2-1 / P2-A / P2-M1 / P2-L1 / P3-16 / P3-17: scan regardless of
  # psql rc. $1 is a file of captured output. $2 is the psql rc (optional,
  # default 0). $3 is the stream label: check-app-role or postchecks (P07).
  # Optional psql:<file>:<n>: prefix (Architect psql_pre).
  # fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc is STOP on any line (no allowlist).
  # A line naming github-actions-arggonstores must match a whole-line
  # allowlist scoped to that stream (grep -Exq or grep -Fx after the prefix
  # strip):
  #   postchecks (P07): P00, P06m (grep -Exq), or one of the 10 exact
  #     PASS P07 owner= whole lines (grep -Fx; kit L151 / L390-L399).
  #   check-app-role: L1500 (grep -Exq), or one of the 11 exact R-D2
  #     notice lines (10 L1029 with oidvectortypes args plus L1495;
  #     grep -Fx; real-psql M57 capture).
  # A non-helper or near-miss signature STOPs. A cross-stream hit STOPs
  # (L1500 is not accepted on P07; P00/P06m are not accepted on
  # check-app-role). Every option B L<n> accepted line, after the prefix
  # strip, must be one of the 30 exact lines (3 per helper; exact role,
  # exact signature, exact via path, ending '(expires c_dayc_expiry
  # 2026-11-26)'; grep -Fx).
  local log=$1 rc=${2-0} label=${3:-Day C log} line found bare ok
  local psql_pre='(psql:[^[:space:]]+:[0-9]+: )?'
  local re_p00="${psql_pre}NOTICE:  INFO P00 phase=dayB user=github-actions-arggonstores now_utc=[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}Z"
  local re_p06m="${psql_pre}NOTICE:  INFO P06m member=github-actions-arggonstores admin=t inherit=f set=f  \(PG16: creator gets ADMIN-only membership\)"
  local re_l1500="${psql_pre}NOTICE:  app role check passed: arggon_app and its members own nothing in public; the only accepted ADMIN member is the named migrator's admin-only membership \(\"github-actions-arggonstores\"\)"
  for s in \
    'option B exception EXPIRED' \
    'requires M57 in __EFMigrationsHistory (absent)' \
    'option B exception inert'
  do
    if grep -qF -- "$s" "$log"; then
      echo "STOP: Day C log contains '$s'" >&2
      exit 1
    fi
  done
  while IFS= read -r line || [ -n "$line" ]; do
    if printf '%s\n' "$line" | grep -qiF 'fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc'; then
      echo "STOP: Day C log names fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc" >&2
      exit 1
    fi
    if printf '%s\n' "$line" | grep -qF 'github-actions-arggonstores'; then
      bare=$line
      printf '%s\n' "$line" | grep -qE '^psql:[^[:space:]]+:[0-9]+: ' \
        && bare=$(printf '%s\n' "$line" | sed -E 's/^psql:[^[:space:]]+:[0-9]+: //')
      ok=0
      if [ "$label" = "postchecks (P07)" ]; then
        if printf '%s\n' "$line" | grep -Exq "$re_p00|$re_p06m"; then
          ok=1
        elif grep -Fxq -- "$bare" <<'P07ALLOW'
NOTICE:  PASS P07 public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.purge_state_transition(uuid,text,text,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
NOTICE:  PASS P07 public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
NOTICE:  PASS P07 public.subscription_constancia_retention_audit() owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
NOTICE:  PASS P07 public.subscription_constancia_release_legal_hold(uuid,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
P07ALLOW
        then
          ok=1
        fi
      elif [ "$label" = "check-app-role" ]; then
        if printf '%s\n' "$line" | grep -Exq "$re_l1500"; then
          ok=1
        elif grep -Fxq -- "$bare" <<'RD2ALLOW'
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, integer) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_credit_note_mark_authorized(uuid, text, date, date, text, text, text, text, text, text, text) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_invoice_attempts_purge_expired(uuid, date, integer) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_invoice_mark_authorized(uuid, text, date, date, text, text, text, text, text, text, text) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_authorization_mint(uuid, text, text, text, bigint, text, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_state_ensure_pending(uuid, timestamp with time zone, timestamp with time zone) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_state_mark_export_completed(uuid, timestamp with time zone, timestamp with time zone, text, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_state_transition(uuid, text, text, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.subscription_constancia_release_legal_hold(uuid, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.subscription_constancia_retention_audit() owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2 SECURITY DEFINER owner exception active: 10 of 10 named helpers owned by the LOGIN migrator "github-actions-arggonstores", temporary until the NOLOGIN owner D3
RD2ALLOW
        then
          ok=1
        fi
      fi
      if [ "$ok" -ne 1 ]; then
        echo "STOP: Day C log names github-actions-arggonstores outside the allowlisted line shapes" >&2
        exit 1
      fi
    fi
  done < "$log"
  if ! grep -qF 'option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291)' "$log"; then
    if grep -qE 'ERROR:|FATAL:|psql: error' "$log"; then
      echo "STOP: $label psql ERROR (rc=$rc)" >&2
      grep -E 'ERROR:|FATAL:|psql: error' "$log" | head -3 >&2
      exit 1
    fi
    if [ "$rc" -ne 0 ]; then
      echo "STOP: $label failed (rc=$rc)" >&2
      exit 1
    fi
    echo "STOP: missing option B accepted by Gonzalo header" >&2
    exit 1
  fi
  found=$(grep -E 'option B L[0-9]+ accepted:' "$log" || true)
  if [ -n "$found" ]; then
    while IFS= read -r line; do
      bare=$line
      printf '%s\n' "$line" | grep -qE '^psql:[^[:space:]]+:[0-9]+: ' \
        && bare=$(printf '%s\n' "$line" | sed -E 's/^psql:[^[:space:]]+:[0-9]+: //')
      grep -Fxq -- "$bare" <<'LALLOW' \
        || { echo "STOP: option B accepted line is not one of the 30 exact L1/L2/L3 lines" >&2; exit 1; }
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_state_transition(uuid,text,text,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.subscription_constancia_retention_audit() via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.subscription_constancia_release_legal_hold(uuid,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_state_transition(uuid,text,text,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.subscription_constancia_retention_audit() via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.subscription_constancia_release_legal_hold(uuid,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_state_transition(uuid,text,text,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.subscription_constancia_retention_audit() via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.subscription_constancia_release_legal_hold(uuid,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
LALLOW
    done <<FOUND
$found
FOUND
  fi
}
echo "check-app-role: $(sha256sum "$rolef")"
echo "SHOW search_path (before check-app-role):"
psql -X -At -d "$CONN" -c 'SHOW search_path' || { echo "STOP: cannot SHOW search_path before check-app-role" >&2; exit 1; }
car_rc=0
car_out=$(psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -f "$rolef" 2>&1) || car_rc=$?
printf '%s\n' "$car_out"
echo "release-postchecks.sql: $(sha256sum sql/release-postchecks.sql)"
echo "SHOW search_path (before postchecks):"
psql -X -At -d "$CONN" -c 'SHOW search_path' || { echo "STOP: cannot SHOW search_path before postchecks" >&2; exit 1; }
p07_rc=0
p07_out=$(psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -v phase=dayB -f sql/release-postchecks.sql 2>&1) || p07_rc=$?
printf '%s\n' "$p07_out"
carf=
p07f=
carf=$(mktemp ./dayc-car.XXXXXX) || { echo "STOP: cannot write scan temp" >&2; exit 1; }
trap 'rm -f "$carf" "${p07f-}"' EXIT
p07f=$(mktemp ./dayc-p07.XXXXXX) || { echo "STOP: cannot write scan temp" >&2; exit 1; }
printf '%s\n' "$car_out" > "$carf"
printf '%s\n' "$p07_out" > "$p07f"
# Scan each stream on its own so a missing header or STOP string on
# check-app-role cannot be masked by P07x, or the other way around.
# The same output gate applies to P07x (the frozen kit already emits these strings).
# A real psql ERROR / nonzero rc is reported as an ERROR (or failed rc),
# not as a missing header (Reviewer L3).
dayc_scan "$carf" "$car_rc" "check-app-role"
dayc_scan "$p07f" "$p07_rc" "postchecks (P07)"
rm -f -- "$carf" "$p07f"
[ "$car_rc" -eq 0 ] || { echo "STOP: check-app-role failed" >&2; exit 1; }
[ "$p07_rc" -eq 0 ] || { echo "STOP: postchecks (P07) failed" >&2; exit 1; }
EOF
rcs=("${PIPESTATUS[@]}")
[ "${rcs[0]}" -eq 0 ] && [ "${rcs[1]}" -eq 0 ] || { echo "STOP: guard/psql rc=${rcs[0]} tee rc=${rcs[1]}" >&2; exit 1; }
```

A missing, unpublished or placeholder Day C sha set, or one that still names any of the superseded hashes (`61dca2a8…`, `389ccf06…`, `78f4c28a…`, `fbc117df…`, `bf3e6fb0…`, or the pin hashes `1895e2ea` / `30c12005…`), is **STOP**. `--check` passing alone is not sufficient: it only proves the kit is consistent with the current pin `3e4ad07a`, not that `EXPECT_*` match Security's set-gate. **Do not use** the release-commit `scripts/db/check-app-role.sql`. #1290 and then #1294 merge only after M57 has run on prod, so neither is in the release commit. Day A and Day B keep using the release commit (#1286 only). The pipeline phase `releasePrechecksPhase=dayB-post` (see [dayB-post](#dayb-post-post-deploy-hard-stop-2026-11-12-day-c-after-w4m57-and-the-next-releases-post-deploy-check)) is the **only** allowed runner against prod. It runs the same bytes (the byte copy `scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql`, sha `fa3c6c86…`, and `scripts/db/release-postchecks.sql` — frozen kit `51001fc6…`; the next-release repo copy is `6c777f9a…` and its wrapper `PINNED_POST_SHA` needs the re-gate — both hard-coded in the wrapper), with the same STOP strings, header, 30 exact L-lines and stream allowlists through the ported `dayc_scan`, with an empty WARNING allowlist. This fence is rehearsal/clone-only and is never run against prod; a failed or unavailable pipeline phase is Day C **NO-GO**, with no manual fallback. No flag, env var or pipeline parameter downgrades these checks; the only exceptions are the named `admin_set_role` and Gonzalo's accepted option **B**: a named, expiring path exception for exactly three implicit lines on the 10 helpers only, matched on role plus path, never by prefix — L1 `api_identity-zte5gyclyjcfe` via `azure_pg_admin`, L2 `db_scripts_identity-zte5gyclyjcfe` via `azure_pg_admin`, L3 `azure_pg_admin`'s platform-implicit path — until step 3 (IaC) is completed on prod or Day C + 14 days, whichever comes first, with M57 applied and the three flags (PlatformInvoicing, OperationalPurge, PlatformAdmin) verified false. The #1293 export-hook precondition above is also a Day C precondition. **An M57 WARNING plus a failing P07** for those three lines is expected: the clone's q12 (2026-11-10) showed the `azure_pg_admin` path is platform-implicit (no ACL entry, no membership edge), so M57 cannot remove it. Option A (Entra admin removal before Day C) is withdrawn: Aspire re-adds the Entra admins on every deploy.
- **Expiry:** the bound is until step 3 (IaC) is completed on prod or Day C + 14 days, whichever comes first. `c_dayc_expiry` is the ART calendar date Day C + 14; the exception holds through that date inclusive (ART today ≤ `c_dayc_expiry`) and is expired from 00:00 ART the next day (the SQL compares `(now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date` to `c_dayc_expiry` and, when today > `c_dayc_expiry`, raises WARNING `option B exception EXPIRED`; the exception is inert and every azure_pg_admin line FAILs. That WARNING can arrive with exit 0 when there is no admin path; the Day C fence STOPs on `option B exception EXPIRED`, `requires M57 in __EFMigrationsHistory (absent)` or `option B exception inert` regardless of the exit code, and must never treat that output as green). The date is set (`c_dayc_expiry` = 2026-11-26 at the latest Security-gated code `3be1c510`). An inert exception (`c_dayc_expiry` NULL) is a **STOP** on Day C. If Day C slips, a new gated commit is required, never an in-place bump of the date. An expired, M57-absent or inert exception on Day C is **STOP**. Any extension needs a new acceptance from Gonzalo.
- **Day C STOP rule (the fence: rehearsal/clone only; on prod the `dayB-post` pipeline phase applies the same rule):** run each of those files by its kit path. Log each file's sha256, the session's `SHOW search_path` (one `psql -X -At -c 'SHOW search_path'` on the same `$CONN`, logged before each check psql runs; Security P3-7: each kit check file then pins `pg_catalog, public, pg_temp` with `pg_catalog.set_config` before `BEGIN` and logs `SHOW search_path` again; the pinned `scripts/db/d3-owner-checks.sql` copy does **not** pin `search_path` itself, so every d3-owner-checks psql run, including the Day C baseline compare, also logs one `psql -X -At -c 'SHOW search_path'` on the same `$CONN` immediately before it — Security final-gate P3), the full P07/P07x output, the `--check` output, line 1 of `sql/optb-pin.sha256`, and the postchecks pin-check output. (1) The fence's first check compares `sha256sum` of both `sql/optb-pin.sha256` and `sql/release-postchecks.sha256` to hard-coded `EXPECT_OPTB_PIN_SHA` and `EXPECT_POSTCHECKS_SHA` (filled at the re-pin from Security's final Day C set-gate PASS, [comment 6782877373](https://github.com/Arggon/ArggonStores/pull/1297#issuecomment-6782877373): `EXPECT_OPTB_PIN_SHA` = `824482ed5fdee80148bded2cd118a0602bbdbe133e631e2a88d4c65ab37f486c`, `EXPECT_POSTCHECKS_SHA` = `e2b9d9a76f7fb3d4a8c28190cecffe232d52504eac01c0cb0ee55f5a1364ecbc` — the sha256 of the pin file `sql/release-postchecks.sha256`, not of `release-postchecks.sql` `51001fc6…`; never from a value on the kit disk. These values hold only for the frozen kit FINAL-KIT-SET-20261110-2054: any change to the postchecks SQL, the optb pin, the pinned check-app-role copy or the sync script voids them and needs a new set gate. Values in any earlier comment, including 6778838334, are not usable.). It STOPs if either is unfilled (still the placeholder, or not exactly 64 hex) or does not match the file. A mismatch is **STOP**. This whole-file sha comparison already covers a second line or a swapped path. (2–3) Only then run the wrapped runbook one-liner (`test ! -L sql`; `test -f`/`-r`/`-s` on the sha file and `sql/optb-pin.sha256` and `test -f`/`-r` on `sql/release-postchecks.sql`, plus `test ! -L` on all three; `sha256sum --strict -c`, never `--ignore-missing`; exactly one line, exact path `sql/release-postchecks\.sql`; `grep -qF` of the full superseded hashes `61dca2a8c4b47f4c001c94d667ac706891e5c15b7995d40d0c960d4b1524aec6`, `389ccf060f3aef0e01970c60fb34d18ad2625164a529f40a7d64b5b4a1c991b3`, `78f4c28a8ed1e7e88c993c433427e62d4852e62a195dba6bb520c11610e6992a`, `fbc117df6006124441dad776c9663182e5b73b64aa179e19b83818d91104ce87` (briefly the live kit `release-postchecks.sql` at about 17:55 ART; Reviewer [5849796025](https://github.com/Arggon/ArggonStores/pull/1297#pullrequestreview-5849796025)) and `bf3e6fb085e5e9632edbc91219af27d19de439c0c6969624508441260fe707ab` (superseded by the post-#1301 regen `51001fc6…`, 19:51 ART; `51001fc6` is final only if Security's Day C set gate names it), plus the pin hashes `1895e2eaef93250e404ee67ebed345634d1ddbd7` and `30c12005d0ef4f6834fd810562aa5db40fcf04521917487b3435a39cb66fb709`; then, only after the guard, `psql … -v phase=dayB` (the kit's post-W4/M57 phase) with a separate `STOP: postchecks (P07) failed` if it fails). A pin-check failure prints `STOP: pin check failed`. After the guard, the fence also runs the pinned check-app-role (sha verified against `sql/optb-pin.sha256` line 2; `STOP: check-app-role pin check failed`) and scans each of the check-app-role and P07x/postchecks streams regardless of the psql exit code: **STOP** on `option B exception EXPIRED`, `requires M57 in __EFMigrationsHistory (absent)` or `option B exception inert`; require the header `option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291)`; every `option B L… accepted` line, after the prefix strip, must be one of the 30 exact lines (3 per helper; `grep -Fx`; exact role, exact h10 signature, exact via path, ending `(expires c_dayc_expiry 2026-11-26)`); a line naming `github-actions-arggonstores` is **STOP** unless it matches a whole-line allowlist scoped to that stream (`grep -Exq` or `grep -Fx`, with the Architect `psql_pre`): on the postchecks (P07) stream, kit P00, kit P06m, or one of the 10 exact `PASS P07 public.<helper>(<exact args>) owner=github-actions-arggonstores …` whole lines (`grep -Fx`; kit `sql/release-postchecks.sql` L151 format, signatures L390–L399); on the check-app-role stream, L1500 or one of the 11 exact R-D2 notice lines (10 L1029 with `oidvectortypes` args plus L1495; `grep -Fx`). A `PASS P07 … owner=` or R-D2 line for a non-helper or a near-miss signature is **STOP**. A cross-stream hit is **STOP**. `fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc` is **STOP** on any line (no allowlist for the OID). The same gate applies to P07x (the frozen kit already emits these strings). Scan temps are removed by an `EXIT` trap. A later nonzero rc prints `STOP: check-app-role failed` or `STOP: postchecks (P07) failed`. An empty or unset `CONN` prints `STOP: CONN empty`. Run under `tee -a` with `PIPESTATUS[0]` and `[1]` checked (or `script -e -c`); log writable first (`umask 077`, `test ! -L` on the log before `: >>`). The guard must abort the session; reading `$?` by eye is not enough. `$CONN` must be exported. **STOP** if `sql/release-postchecks.sha256` is missing, unpublished, empty or a placeholder, if it is not exactly one line whose path field is exactly `sql/release-postchecks.sql` (no other path, no `..`), if the wrapped runbook one-liner fails, if `sql/sync-optb-constants.sh --check` fails, if the on-disk `sql/optb-pin.sha256` or `sql/release-postchecks.sha256` differs from the exact contents (or sha256) recorded in Security's gated Day C set, if the check-app-role sha differs from `sql/optb-pin.sha256`, if the Day C set still names any of the superseded hashes (`61dca2a8…`, `389ccf06…`, `78f4c28a…`, `fbc117df…`, `bf3e6fb0…`, or the pin hashes `1895e2ea` / `30c12005…`), or on any failure beyond the three accepted lines (L1 `api_identity-zte5gyclyjcfe` via `azure_pg_admin`, L2 `db_scripts_identity-zte5gyclyjcfe` via `azure_pg_admin`, L3 `azure_pg_admin`'s platform-implicit path, on the 10 helpers only). No cutover; the dev app stays at 0% or isn't deployed; the master app keeps serving; no ad hoc GRANT/REVOKE. `--check` passing alone is not sufficient (it only proves the kit is consistent with the current pin `3e4ad07a`, not that `EXPECT_*` match Security's set-gate). Gonzalo decides; any extension needs a new acceptance from him.
- **Pin lifecycle:** the Day C pin is `3e4ad07a` (same blob `fa3c6c86…` as the earlier Security-gated `3be1c510`; `c_dayc_expiry` is `2026-11-26`). The `1895e2ea` / `30c12005…` pin (then expiry NULL) is superseded and is not for Day C. `bf3e6fb0…` (superseded by the post-#1301 regen `51001fc6…`, 19:51 ART; `51001fc6` is final only if Security's Day C set gate names it) stays on the superseded-hash list; Security's final set gate ([comment 6782877373](https://github.com/Arggon/ArggonStores/pull/1297#issuecomment-6782877373)) names `51001fc6…` via `sql/release-postchecks.sha256`. If Day C slips, the fence's 30 accepted `option B L…` lines (each ending `(expires c_dayc_expiry 2026-11-26)`) must be regenerated, with the new expiry, in the same new Security-gated set as the new expiry commit (Reviewer L2); until then the fence STOPs every healthy run. `EXPECT_*` come only from Security's final Day C set-gate comment (the one that says it is the set PASS); values in any earlier comment, including 6778838334, are not usable. The path is `rehearsal/check-app-role@<first 8 of the pinned commit>-strict-followup.sql`. The pin moves only in the Security-gated set together with the expiry commit. The re-pin step (remove the final sha from the superseded list, if present) found the final `release-postchecks.sql` sha `51001fc6…` was not on the list, so nothing was removed; `bf3e6fb0…` stays. At merge time, #1294's repo `scripts/db/check-app-role.sql` must equal the pinned sha. **Any** commit on #1290 or #1294 after the pinned head needs Security's re-gate and a re-pin. The #1291 step 3 PR removes all three constants (`c_dayc_expiry`, `c_optb_api_login`, `c_optb_db_scripts_login`) and never bumps the date.
- **Day C preconditions (all, or NO-GO):** (1) the Day C date is set first; (2) a Security-gated commit on #1294 sets `c_dayc_expiry` to a concrete Day C + 14 date (it may include the pg_temp fix; the latest Security-gated #1294 code is `3be1c510` with `c_dayc_expiry` = 2026-11-26; the Day C pin is `3e4ad07a`; Security gates any further delta from that gated code); (3) a slip needs a new gated commit, never an in-place edit of the kit or the pinned copy; (4) **any** commit on #1290 or #1294 after the pin needs Security's re-gate and a re-pin; (5) at merge time, #1294's `scripts/db/check-app-role.sql` must equal the pinned sha; (6) the #1293 export hook is shipped (see the export-hook precondition above); (7) Gonzalo's OK for the merges and for Day C. Also: M57 applied on prod; FLAGS-OFF (PlatformInvoicing, OperationalPurge, PlatformAdmin all effectively false); the kit's pinned copy has the expiry set; `sql/optb-pin.sha256` and `sql/release-postchecks.sha256` are published in the gated Day C set; the postchecks pin is exactly one line naming exactly `sql/release-postchecks.sql`; the on-disk pin files first match `sha256sum sql/optb-pin.sha256 sql/release-postchecks.sha256` against the sha256 (or exact contents) recorded in Security's gated review (posted outside the kit, never from a value on the kit disk; this whole-file sha comparison already covers a second line or a swapped path); the wrapped runbook one-liner (symlinks refused, including `sql/`; pin files must exist and be readable and non-empty before the `! grep -qF` checks; `sha256sum --strict -c`, never `--ignore-missing`; exact path `sql/release-postchecks\.sql`; `grep -qF` of the full superseded hashes; then the pinned check-app-role (sha verified against `sql/optb-pin.sha256` line 2) and `psql … -v phase=dayB` (the kit's post-W4/M57 phase) only after the guard, with the P2-1 output scan of each stream regardless of psql rc (STOP on `option B exception EXPIRED`, `requires M57 in __EFMigrationsHistory (absent)` or `option B exception inert`; require the `option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291)` header; every `option B L… accepted` line must be one of the 30 exact lines (3 per helper; `grep -Fx`; exact role, exact h10 signature, exact via path, ending `(expires c_dayc_expiry 2026-11-26)`); STOP on `github-actions-arggonstores` unless the line matches a whole-line allowlist scoped to that stream (`grep -Exq` / `grep -Fx`, Architect `psql_pre`): on postchecks (P07), P00 / P06m or one of the 10 exact `PASS P07 public.<helper>(<exact args>) owner=github-actions-arggonstores …` whole lines (`grep -Fx`; kit L151 / L390–L399); on check-app-role, L1500 or one of the 11 exact R-D2 notice lines (10 L1029 with `oidvectortypes` args plus L1495; `grep -Fx`); a non-helper, near-miss, or cross-stream hit is **STOP**; `fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc` is **STOP** on any line; same gate applies to P07x (the frozen kit already emits these strings); scan temps removed by an `EXIT` trap); a later nonzero rc prints `STOP: check-app-role failed` or `STOP: postchecks (P07) failed`; run under `tee -a` with `PIPESTATUS[0]` and `[1]` checked; log writable first (`umask 077`, refuse a symlinked log); `CONN` must be exported and non-empty; the wrapper aborts the session, and reading `$?` by eye is not enough) and `--check` then both pass; and those outputs are logged (a missing, unpublished, empty or placeholder set, one that still names any of the superseded hashes (`61dca2a8…`, `389ccf06…`, `78f4c28a…`, `fbc117df…`, `bf3e6fb0…`, or the pin hashes `1895e2ea` / `30c12005…`), a path other than `sql/release-postchecks.sql`, or any difference from the gated set, is STOP; `--check` or `sha256sum --strict -c` alone is not sufficient). #1290 and then #1294 merge only after M57 has run on prod. Day A and Day B keep using the release commit (#1286 only).
- **Not touched (PR-B):** the table and sequence default ACLs and direct grants for the API login. The app still connects as the API login until PR-B and needs its table DML. PR-B's revokes are re-checked by the strict DEFINER EXECUTE check (#1290) plus a table-ACL assertion so the API login ends with no direct grants.
- **Idempotent:** a re-run prints only the "nothing to" NOTICEs. **Down** is a documented no-op: the pre-state was a Security finding, never created by a migration, and the grantee differs per environment. Down sets `lock_timeout` like every other migration and takes no locks. In a W4 rollback EF runs M57's Down first (a no-op), then `20261110013000` (#1259) and `20261110002435` (#1266) as described above.

After it, confirm with:

```sql
SELECT p.oid::regprocedure, p.proacl FROM pg_proc p
WHERE p.pronamespace = 'public'::regnamespace AND p.prosecdef ORDER BY 1;
SELECT defaclrole::regrole, defaclnamespace::regnamespace, defaclobjtype, defaclacl FROM pg_default_acl ORDER BY 1, 3;
-- the API login: expect false on all 10 (true only through a path M57 WARNed about)
SELECT p.oid::regprocedure, has_function_privilege('<api login>', p.oid, 'EXECUTE') AS api_exec
FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace AND p.prosecdef ORDER BY 1;
```

## Export marker after M57 and before PR-B (#1293)

After M57 plus #1291 step 3, and before PR-B, every Suspended or Cancelled store's merchant export hits `42501` when writing `purge_state_mark_export_completed`. Nothing gets marked, so nothing gets purged (fail-safe). The ops signal is the `retention.export_mark.failed` meter plus the Error-log alert.

A Manager who exports in that window needs a re-export after PR-B, or an ops/DEFINER path, before any purge. The alert on the meter and the Error log is how ops sees the window. A pre-flag-on check of suspended stores with an export audit but no marker is a follow-up, not this change.
