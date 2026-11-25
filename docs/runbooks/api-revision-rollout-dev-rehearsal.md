# Dev ACA rehearsal: zero-percent API rollout (#1280)

> **STATUS: PLAN ONLY. NOT RUN. Needs Gonzalo's explicit OK before any step.** It creates and
> deletes Azure resources in a throwaway resource group under his login. It never touches
> `ArggonStoresProd`, the prod Container App, the prod database or DNS.

Purpose (Architect H2, Security re-gate of 05347a77): prove on a real Container App the two
behaviours the harness only simulates, plus the helper's `label`, `shift`, `retire`, `abort`,
`held`, `commit-of` and `drop-entry` (the ingress fallback at the deploy Bicep's api-version,
Architect H6) against the real az CLI:

- **(a)** `az containerapp revision deactivate` on a 0% revision that still has a traffic entry
  (`retire`, the post-shift clean-up, `abort`);
- **(b)** `az containerapp revision label add --revision <new>` moves `rel` off the AppHost's
  `{latestRevision: true, weight: 0, label: rel}` entry.

The rehearsal runs the real `scripts/deploy/api-revision-rollout.sh` from a checkout of the PR head.
That script has the Container App name `api` built in, so the dev app is called `api` too, in its own
resource group.

## 0. Preconditions and stop rules

- Gonzalo's OK recorded (who, when). Run it in Azure Cloud Shell (bash) under his login, from a
  checkout of the PR head: `git clone https://github.com/Arggon/ArggonStores && cd ArggonStores &&
  git checkout <head sha>`.
- **Stop at once** (and go to step 9, Cleanup) if any command below:
  - targets a resource group other than `$RG`;
  - asks to register a resource provider (Microsoft.App is already registered for prod; never
    register Microsoft.Network);
  - shows 2FA, a passkey or a captcha (stop and hand it to Gonzalo);
  - or shows an output that differs from "Expected" (record it; it means the code must change
    before Day C).
- No real secrets are involved: a public sample image and no registry credentials. The app gets
  one **dummy** secret (`rehearsal-dummy`, a fixed non-sensitive string) referenced by the env var
  `DUMMY_SECRET`, only so step 7 proves that an ingress-only PATCH keeps secrets (Security P3-A).
  Read it back by name only, never with `az containerapp secret show` or `--show-values`.

```bash
export RG=rg-arggon-rehearsal-1280 LOC=brazilsouth ENV=cae-rehearsal-1280 AZURE_RESOURCE_GROUP=rg-arggon-rehearsal-1280
IMG=mcr.microsoft.com/k8se/quickstart:latest
SHA_A=1111111111111111111111111111111111111111   # stands in for the hold's commit
az account show --query "{sub:id, user:user.name}" -o table    # Expected: Gonzalo's subscription
```

## 1. Setup (about 3 min)

```bash
az group create -n "$RG" -l "$LOC" -o none
az containerapp env create -g "$RG" -n "$ENV" -l "$LOC" --logs-destination none -o none
az containerapp create -g "$RG" -n api --environment "$ENV" --image "$IMG" \
  --ingress external --target-port 80 --revisions-mode multiple --min-replicas 0 --max-replicas 1 \
  --secrets rehearsal-dummy=not-a-real-secret-1280 --env-vars DUMMY_SECRET=secretref:rehearsal-dummy \
  --revision-suffix r0 -o none
az containerapp update -g "$RG" -n api --revision-suffix r1 --set-env-vars STEP=r1 -o none
az containerapp ingress traffic set -g "$RG" -n api --revision-weight api--r1=100 api--r0=0 -o none
az containerapp revision list -g "$RG" -n api --query "[].{n:name,a:properties.active,w:properties.trafficWeight}" -o table
```
Expected: `api--r0` active at 0 and `api--r1` active at 100. `r0` is the older active revision that
the post-shift clean-up has to deactivate. The dummy secret, by name only (Security P3-A):
```bash
SECQ="{secrets: sort(properties.configuration.secrets[].name), ref: properties.template.containers[0].env[?name=='DUMMY_SECRET'].secretRef | [0]}"
az containerapp show -g "$RG" -n api --query "$SECQ" -o json
```
Expected: `{"secrets": ["rehearsal-dummy"], "ref": "rehearsal-dummy"}`.

## 2. Simulate the AppHost's labeled deploy (the hold)

Apply the exact traffic block the AppHost publishes, then create the new revision with the
recorded commit:
```bash
# Security P3-E: the exported yaml (secret names, env values) goes in a private temp dir, never
# the current directory or a checkout. The trap removes it when this shell exits; step 9 also does.
APPDIR="$(mktemp -d)" && chmod 700 "$APPDIR" && trap 'rm -rf "$APPDIR"' EXIT
az containerapp show -g "$RG" -n api -o yaml > "$APPDIR/app.yaml"
# Edit $APPDIR/app.yaml: properties.configuration.ingress.traffic must be exactly
#   - revisionName: api--r1
#     weight: 100
#   - latestRevision: true
#     weight: 0
#     label: rel
# and set properties.template.revisionSuffix: r2, plus a template.containers[0].env entry
#   - name: ARGGON_RELEASE_COMMIT
#     value: 1111111111111111111111111111111111111111
# Keep properties.configuration.secrets and the DUMMY_SECRET env entry (secretRef) as they are. If
# ACA rejects the yaml because the exported secret has no value, set only that dummy value
# (not-a-real-secret-1280), never a real one.
az containerapp update -g "$RG" -n api --yaml "$APPDIR/app.yaml" -o none
az containerapp ingress traffic show -g "$RG" -n api -o json
az containerapp hostname list -g "$RG" -n api -o json     # the hold's hostname baseline: keep it in the session log
```
Expected: `[{revisionName: api--r1, weight: 100}, {latestRevision: true, weight: 0, label: rel}]`,
and `latestRevisionName` is `api--r2`. The hostname list is `[]` on the dev app (on prod it is the
hold / Day C baseline, `api.arggonstores.com`); keep this output, step 7d compares against it.
**Stop** if ACA rejects the yaml.

## 3. `current`, `label`: proves (b)

```bash
scripts/deploy/api-revision-rollout.sh current          # Expected stdout: api--r1 (warns: 3 active revisions, want at most 2)
scripts/deploy/api-revision-rollout.sh label api--r1    # Expected stdout: api--r2; stderr "Pinning label rel to api--r2 by name"
az containerapp ingress traffic show -g "$RG" -n api -o json
```
Expected after `label`: `rel` appears **once**, on `{revisionName: api--r2, weight: 0, label: rel}`.
The `latestRevision` entry has **no** label, and `api--r1` keeps 100.
**Stop** if `label` exits non-zero with `is not pinned to api--r2 alone`: (b) does not hold, and the
AppHost must label by name instead (a deterministic `revisionSuffix`).

## 4. `held`, `commit-of`

```bash
scripts/deploy/api-revision-rollout.sh held                  # Expected: api--r2
scripts/deploy/api-revision-rollout.sh commit-of api--r2     # Expected: 1111111111111111111111111111111111111111
scripts/deploy/api-revision-rollout.sh commit-of api--r1     # Expected: exit 1, "no recorded release commit"
```

## 5. Label URL, then `shift` (with the clean-up of `r0`)

```bash
FQDN=$(az containerapp show -g "$RG" -n api --query properties.configuration.ingress.fqdn -o tsv)
curl -s -o /dev/null -w '%{http_code}\n' "https://${FQDN%%.*}---rel.${FQDN#*.}/"   # Expected: 200 (served by api--r2)
scripts/deploy/api-revision-rollout.sh shift api--r2 api--r1; echo "rc=$?"
```
Expected: `Pre-shift checks passed ...`, `Traffic shifted: api--r2=100%, api--r1=0%`,
`Deactivated older revision api--r0 (was at 0%)`, and `rc=0`.
Then check `az containerapp revision list -g "$RG" -n api --query "[?properties.active].name" -o tsv`:
it should list `api--r1` and `api--r2`.
**Stop** if the exit code is 3 with `Could not deactivate older revision api--r0`: record the az
error (`r0` has no traffic entry, so this is not (a)).

## 6. `retire`: proves (a)

`api--r1` still has a traffic entry `{revisionName: api--r1, weight: 0}`.
```bash
az containerapp ingress traffic show -g "$RG" -n api -o json      # Expected: the api--r1 entry is still listed, at 0
scripts/deploy/api-revision-rollout.sh retire api--r1 api--r2; echo "rc=$?"
az containerapp revision list -g "$RG" -n api --query "[?properties.active].name" -o tsv
```
Expected: `Retired previous revision api--r1 (deactivated)`, `rc=0`, and only `api--r2` active.
If it exits 1 with `Could not deactivate api--r1`, (a) does **not** hold: run step 7 (the fallback)
now, on the still-active `api--r1`. If `retire` passed, run step 7 anyway: it proves the fallback's
pinned api-version and the PATCH on the deactivated `api--r1`, whose traffic entry is still listed.

## 7. Fallback `drop-entry`: pinned api-version (H6), PATCH, re-run, then deactivate

The fallback is the helper's `drop-entry <prev> <new>` subcommand, so the rehearsal runs the same
code as prod (Architect H3/H6/N4, Security P3-2). It GETs and PATCHes with `az rest` at
`ACA_API_VERSION`, which is the api-version the deploy Bicep uses for `Microsoft.App/containerApps`
(`2025-10-02-preview`, written by Aspire.Hosting.Azure.AppContainers 17.0.0 in
`api/api.bicep`, re-verified 2026-11-25; the client integration stays at 13.6.5 because NuGet
has no stable 17.0.0 for it). Before the PATCH it checks that the GET at that version has every
non-empty ingress field that `az containerapp show` returns, and the same `customDomains`. It asserts
the entry (exactly one entry names `<prev>`, at weight 0 and with no label, and the other weights
sum to 100). Otherwise it exits 1 and sends no PATCH. Each wait is capped at 60 checks 5 s apart
(`ROLLOUT_WAIT_TRIES` / `ROLLOUT_WAIT_SECONDS`) and stops at once on `Failed` or `Canceled`. The
snapshots stay in a `mktemp -d` directory (mode 700) that is removed on exit. Secrets are kept by
name only, and no snapshot content is printed: a failed diff names the section, never values.

**7a. The pinned api-version (H6), read-only:**
```bash
grep -n '^ACA_API_VERSION=' scripts/deploy/api-revision-rollout.sh
# Expected: ACA_API_VERSION=2025-10-02-preview
API=$(sed -n 's/^ACA_API_VERSION=//p' scripts/deploy/api-revision-rollout.sh)
az provider show -n Microsoft.App --query "resourceTypes[?resourceType=='containerApps'].apiVersions | [0]" -o tsv | tr '\t' '\n' | grep -x "$API"
# Expected: 2025-10-02-preview (the version is offered; a no-output result means stop)
ID=$(az containerapp show -g "$RG" -n api --query id -o tsv)
az rest --method get --url "https://management.azure.com${ID}?api-version=${API}" \
  --query "{state: properties.provisioningState, ingress: keys(properties.configuration.ingress), domains: length(properties.configuration.ingress.customDomains || \`[]\`)}" -o json
# Expected: state Succeeded; ingress lists external, targetPort, traffic, customDomains, ... (key names only)
```
**Optional** (from any checkout with the .NET SDK, no Azure): `aspire publish -o /tmp/apphost-bicep`
from `aspire/ArggonStores.AppHost`, then `grep -rho 'Microsoft.App/containerApps@[0-9a-z-]*'
/tmp/apphost-bicep` should print `Microsoft.App/containerApps@2025-10-02-preview`. If the Aspire
package is bumped, re-check this and `ACA_API_VERSION` (`deploy-gates-yaml.test.sh` pins both).

**7b. `drop-entry`:** run nothing else on the app meanwhile: the GET and the PATCH use no
If-Match/ETag (Security P3-B), and the helper prints that warning first.
```bash
az containerapp show -g "$RG" -n api --query "$SECQ" -o json      # P3-A before: names only
scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"
az containerapp show -g "$RG" -n api --query "$SECQ" -o json      # P3-A after: must be identical
az containerapp ingress traffic show -g "$RG" -n api -o json
az containerapp revision list -g "$RG" -n api --query "[?properties.active].name" -o tsv
```
Expected, in order:
- `WARNING: no other deploy, pipeline run or ingress/traffic edit on Container App api may run while drop-entry runs ...`;
- `Before-state kept (no literal values, every value hashed; content not printed):
  DROP_ENTRY_BEFORE=<path under ~/drop-entry-keep> DROP_ENTRY_BEFORE_SHA=<64 hex>. Share only this
  path and sha256 ...` (Architect P-1, Security P3-C/P2-1). Keep this whole run-1 output. The file
  is mode 600, created exclusively, and holds a header (prev, new, api-version, subscription,
  resource group, app id, salt) plus every configuration/template/traffic/binding value as a salted
  `sha256:<hex>`, never the value. The salt is stored in the file, so low-entropy values (ports,
  booleans, replica counts, image tags, revision names) stay guessable from it: that is why the file
  is mode 600, never shared and deleted when done. Never attach it and never `cat` it into the
  session log: share only its path and sha256. The keep dir (`DROP_ENTRY_KEEP_DIR`, default
  `~/drop-entry-keep`, mode 700) is refused inside a git repository (work tree, `.git` or bare repo,
  found by git or by a `.git` in any parent; a git error also refuses) or under `/workspace`;
- `Removing the traffic entry of api--r1 (weight 0) with az rest PATCH at api-version 2025-10-02-preview`;
- `customDomains before:  | after: ` (none on the dev app; on prod the same names on both sides);
- `PATCH verified: only the traffic entry of api--r1 was removed (configuration, template, latestRevisionName, active revisions and hostname bindings unchanged)`;
- `Dropped the traffic entry of api--r1 and deactivated it (api--r2 keeps 100%)` if `api--r1` was
  still active, or `api--r1 has no traffic entry and is already inactive; nothing to do` if step 6
  retired it;
- `Before-state deleted (api--r1 inactive, PATCH verified): <path>. Record DROP_ENTRY_BEFORE_SHA=<sha>
  in the decision.` (Architect H3): the PATCH is verified and `api--r1` is inactive, so the file is
  gone (`test ! -e <path>`); write its sha256 in the Record;
- `rc=0`, a traffic list with no `api--r1` entry, and only `api--r2` active;
- the two `$SECQ` outputs are identical, `{"secrets": ["rehearsal-dummy"], "ref": "rehearsal-dummy"}`:
  the ingress-only PATCH kept the secret and its env `secretRef` (Security P3-A).

**7c. Re-run (Architect N4/M1).** The PATCH is already applied, so the re-run never sends a
second one. It repeats every check it still can, and it deactivates only with an explicit ack:
```bash
scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"
```
Expected: `Re-run: the traffic entry of api--r1 is already removed ... Re-checked now: api--r1 gone,
the rest sums to 100 with api--r2=100, ingress fields and customDomains match az containerapp show,
hostname bindings = customDomains, configuration/template projection = az containerapp show,
latestRevisionName = api--r2 ...`, then `api--r1 has no traffic entry and is already inactive;
nothing to do`, and `rc=0`. The log shows no `az rest --method patch`.

**7d. Re-run against an active revision (Architect M1/P-1, Reviewer 5847502466, Security
P3-C/P3-D).** This is the case of a PATCH that errored or timed out after ARM applied it. It
exercises the final code: the refusal, the fail-closed BEFORE checks, and the acked re-run that
diffs against a run 1's kept file. 7b deleted its file (PATCH verified, `api--r1` inactive), so
first make a run 1 that keeps one: give `api--r1` back its weight-0 entry, then run `drop-entry`
with the deactivate withheld once. `AZ` is the helper's az seam, rehearsal-only (Architect M1): the
helper refuses a non-default `AZ` under any CI marker and unless `AZURE_RESOURCE_GROUP` starts with
`rg-arggon-rehearsal-`. The wrapper lives in step 2's private `$APPDIR`, refuses any call that does
not target `rg-arggon-rehearsal-1280`. The only allowed resource-group form is exactly one
space-form `-g rg-arggon-rehearsal-1280` (the helper emits only that). Concatenated short-option values
(`-gX`, `-g=X`, `-uX`, `-u=X`) are refused, as is a second `-g`. Long options are an
exact allowlist (`--url`/`--uri` and their `=` forms, `--output`, `--query`, `--method`,
`--body`, `--headers`, `--name`, `--revision`, `--revision-weight`, `--yaml`); anything
else that starts with `--` is refused, including `--resource-group`, `--resource`, `--re`,
`--subscription`, `--su`, `--ids`, and any other abbreviation. It also refuses `account`,
`login` and `logout` regardless of `-g` (command tokens are matched in
lowercase, so `ACCOUNT` and `REST` classify the same as `account` and `rest`,
and `revision Deactivate` is withheld like `deactivate`). It accepts
`az rest` only when `rest` is an exact subcommand token and `--url` / `--uri` / `-u` is
`https://management.azure.com/subscriptions/<id>/resourceGroups/rg-arggon-rehearsal-1280/providers/...`,
and refuses a URL that contains `/./`, `/../`, a trailing `/.` or `/..` segment,
`%2e`/`%2f` (any case), or a backslash (az's urllib3 would otherwise normalize
those past the rehearsal-RG anchor).
It refuses any argv token that starts with `@` (az expands `@file` before parsing), and any
`--option=@...`, except the value of a single `--body` (`--body @<path>` or `--body=@<path>`),
which is how the helper sends the PATCH body; a second `--body` is refused. The deactivate is
withheld by the command tokens alone, so a leading option (`-o none containerapp revision
deactivate ...`) is still withheld.
It passes every other call to the real az, so the
PATCH is real and verified and only the deactivate fails, which is the state a failed deactivate or
an errored PATCH leaves. The RG is checked first; nothing is restored unless it is the rehearsal RG:
```bash
if [ "$RG" = rg-arggon-rehearsal-1280 ] && [ "${AZURE_RESOURCE_GROUP:-}" = "$RG" ]; then
  az containerapp revision activate -g "$RG" -n api --revision api--r1 -o none
  az containerapp ingress traffic set -g "$RG" -n api --revision-weight api--r2=100 api--r1=0 -o none
else
  echo "STOP: RG / AZURE_RESOURCE_GROUP is not rg-arggon-rehearsal-1280; nothing restored. Stop here, do not run the rest of 7d."
fi
az containerapp ingress traffic show -g "$RG" -n api -o json      # Expected: api--r2 at 100 and an api--r1 entry at 0
cat > "$APPDIR/az-nodeact" <<'WRAP'
#!/usr/bin/env bash
# Rehearsal 7d only: every call must target rg-arggon-rehearsal-1280; the deactivate is withheld.
R=rg-arggon-rehearsal-1280
no() { echo "az-nodeact: refused, not $R: $1 $2" >&2; exit 97; }
cmd= rest=0 g=0 gv= url= skip= body=0 pos=
for a in "$@"; do
  if [ -n "$skip" ]; then
    # Reviewer #1306 M1: the one @ token allowed is the value right after --body
    # (the helper's `--body @"$tmp/patch.json"`); knack replaces it with the file
    # content as that single value. An @ value of any other option is refused.
    case "$a" in @*) [ "$skip" = body ] || no "$@" ;; esac
    case "$skip" in g) g=$((g+1)); gv=$a ;; url) url=$a ;; esac
    skip=
    continue
  fi
  # Security #1306 P3-3: az (knack) expands a standalone @file token before
  # parsing, so refuse any other argv token that starts with @.
  case "$a" in @*) no "$@" ;; esac
  # Security #1306 P3-1 / Reviewer L1: only exactly one space-form -g <RG> may
  # name a resource group. Concatenated short-option values (-gX/-uX, including =) are refused.
  # Long options are an exact allowlist; any other --* (unique-prefix / --ids /
  # --su / --resource / unlisted abbreviation) is refused. --url/--uri are
  # allowlisted so az rest can be URL-anchored; concatenated -u is not.
  case "$a" in
    -g?*|-u?*) no "$@" ;;
    -g) skip=g ;;
    -u) skip=url ;;
    -o|-n) skip=val ;;
    --url|--uri) skip=url ;;
    --url=*|--uri=*) url=${a#*=} ;;
    --body) body=$((body+1)); skip=body ;;
    --body=*) body=$((body+1)) ;;
    --*=@*) no "$@" ;;
    --output|--query|--method|--headers|--name|--revision|--revision-weight|--yaml) skip=val ;;
    --output=*|--query=*|--method=*|--headers=*|--name=*|--revision=*|--revision-weight=*|--yaml=*) ;;
    --*) no "$@" ;;
    -) ;;
    *)
      # Reviewer #1306 L5: az (knack) lowercases command nouns, so classify
      # tokens in lowercase (cmd, rest, and the deactivate check below).
      [ -n "$cmd" ] || cmd=${a,,}
      [ "${a,,}" = rest ] && rest=1
      # Reviewer #1306 N3: positional (command) tokens only, so a leading
      # option such as -o none or -n api can't hide the deactivate.
      pos="$pos ${a,,}"
      ;;
  esac
done
[ -z "$skip" ] || no "$@"
[ "$body" -le 1 ] || no "$@"
case "$cmd" in account|login|logout) no "$@" ;; esac
if [ "$rest" = 1 ]; then
  # Reviewer #1306 L4: urllib3 normalizes /./, /../, %2e/%2f and backslash, so refuse them.
  ul=${url,,}; up=${url%%[?#]*}
  [[ "$url" == *\\* || "$url" == *'/./'* || "$url" == *'/../'* || "$up" == */. || "$up" == */.. || "$ul" == *%2e* || "$ul" == *%2f* ]] && no "$@"
  [[ "$url" =~ ^https://management\.azure\.com/subscriptions/[^/]+/resourceGroups/"$R"/providers/ ]] || no "$@"
  [ "$g" -eq 0 ] || { [ "$g" -eq 1 ] && [ "$gv" = "$R" ]; } || no "$@"
else
  [ "$g" -eq 1 ] && [ "$gv" = "$R" ] || no "$@"
fi
# Reviewer #1306 L5/N3: withhold deactivate case-insensitively, matched on the
# positional tokens wherever the options sit.
case "$pos " in " containerapp revision deactivate "*) echo "az-nodeact: deactivate withheld (rehearsal 7d)" >&2; exit 1 ;; esac
exec az "$@"
WRAP
chmod 700 "$APPDIR/az-nodeact"
AZ="$APPDIR/az-nodeact" scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"
```
Expected: `Before-state kept ... DROP_ENTRY_BEFORE=<path> DROP_ENTRY_BEFORE_SHA=<sha>`, `PATCH
verified: ...`, `Could not deactivate api--r1 after removing its traffic entry`, `rc=1`, and no
`Before-state deleted` line (`api--r1` is still active, so the file stays). Set `KB` / `KS` to the
`DROP_ENTRY_BEFORE` / `DROP_ENTRY_BEFORE_SHA` values it printed (`test -f "$KB"`), then, without
the wrapper:
```bash
scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"
```
Expected: the same `Re-checked now: ...` line, then `Refusing to deactivate api--r1 on a re-run:
this run did not send or verify the PATCH ...`, the hand-check baselines (run 1's kept before-state
file; the hold / Day C `az containerapp hostname list` output, prod `api.arggonstores.com`), and
`rc=1` (nothing deactivated). Then the fail-closed checks, each `rc=1` or `rc=2` with `api--r1` still
active:
```bash
DROP_ENTRY_REVERIFIED=yes scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"     # rc=2: must be exactly api--r1
DROP_ENTRY_REVERIFIED=api--r1 scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?" # rc=1: BEFORE vars required
DROP_ENTRY_REVERIFIED=api--r1 DROP_ENTRY_BEFORE="$KB" DROP_ENTRY_BEFORE_SHA="$(printf '0%.0s' {1..64})" \
  scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"                             # rc=1: sha mismatch
DROP_ENTRY_REVERIFIED=api--r1 DROP_ENTRY_BEFORE="$KB" DROP_ENTRY_BEFORE_SHA="$KS" \
  scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2 </dev/null; echo "rc=$?"                  # rc=2: not a tty
CI=1 DROP_ENTRY_REVERIFIED=api--r1 DROP_ENTRY_BEFORE="$KB" DROP_ENTRY_BEFORE_SHA="$KS" \
  scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"                             # rc=2: refused because CI is set
```
Only after checking by hand against the baselines from before the PATCH (7b's kept file and its
sha256, step 2's hostname list, secret names as in the `$SECQ` query) and recording the
Architect's decision (share that run 1's whole output and only the kept file's path and sha256,
never the file):
```bash
DROP_ENTRY_REVERIFIED=api--r1 DROP_ENTRY_BEFORE="$KB" DROP_ENTRY_BEFORE_SHA="$KS" \
  scripts/deploy/api-revision-rollout.sh drop-entry api--r1 api--r2; echo "rc=$?"
```
Expected: `Re-run: run 1's before-state verified (sha256 ok, same subscription / resource group /
app id); ...`, then `Dropped the traffic entry of api--r1 and deactivated it (api--r2 keeps 100%)`,
`Before-state deleted (api--r1 inactive, PATCH verified): <KB>. Record DROP_ENTRY_BEFORE_SHA=<KS> in
the decision.`, `rc=0`, and `test ! -e "$KB"`. A `STOP: the app differs from run 1's before-state
in (field names only, values not printed): ...` (`rc=1`) instead means something besides the
entry changed since that run 1: record the field names (never values) and stop. If more than 40
fields differ, the line lists 40 and ends `+N more`.

`DROP_ENTRY_REVERIFIED=<prev>` (the exact previous revision name; `yes` is refused) and
`DROP_ENTRY_BEFORE` / `DROP_ENTRY_BEFORE_SHA` are per-run operator inputs on the command line only,
from an interactive terminal. They are never set in a variable group, pipeline variable, profile or
file. The helper refuses them when `TF_BUILD`, `CI`, `GITHUB_ACTIONS`, `AGENT_ID`, `BUILD_BUILDID` or
`SYSTEM_TEAMFOUNDATIONCOLLECTIONURI` is set, or when stdin is not a tty; there is no override.

**Prod order (Architect P-1/H3, Security P2-1).** Keep run 1's output. When asking for the
Architect's decision, share only the kept file's path and sha256 (plus any `STOP` field names),
never the file, and record that decision before the acked run. The helper deletes the file once the
PATCH is verified and `<prev>` is inactive and prints its sha256; record that sha256 in the
decision. A re-run refuses a file whose header names another subscription, resource group or app
id. After the bake window closes, delete whatever is left in the keep dir (`rm -f --
~/drop-entry-keep/drop-entry-*.json`, then `rmdir ~/drop-entry-keep`) and record the sha256s, not
the files. Rehearse on dev first; the prod run needs Gonzalo's OK.

**Stop** (do not deactivate by hand, and do NOT re-run drop-entry blindly) on any exit 1 other than
the expected 7d refusal. That includes `Assert failed`, `lacks ingress fields that az containerapp
show returns`, `customDomains differ`, `The ingress PATCH returned an error; ARM may still have
applied it`, a `provisioningState is Failed`, the wait cap (`after 60 checks`), `After the PATCH these
changed` (exit 1), and a re-run's `projection ... differs`. Every one of these messages says "Do NOT
re-run drop-entry blindly". Record the message. The prod
fallback then needs a different method, decided with the Architect. On prod the same command runs
as `AZURE_RESOURCE_GROUP=ArggonStoresProd scripts/deploy/api-revision-rollout.sh drop-entry <prev>
<new>`, and only with Gonzalo's OK.

## 8. `abort` on a new hold: proves (a) on the latest revision

```bash
# As in step 2: traffic [{api--r2: 100}, {latestRevision: true, weight: 0, label: rel}], suffix r3.
# Write it as $APPDIR/app-r3.yaml (the step 2 private dir), never in the current directory.
az containerapp update -g "$RG" -n api --yaml "$APPDIR/app-r3.yaml" -o none
scripts/deploy/api-revision-rollout.sh label api--r2       # Expected: api--r3
scripts/deploy/api-revision-rollout.sh abort api--r3 api--r2; echo "rc=$?"
az containerapp ingress traffic show -g "$RG" -n api -o json
az containerapp revision list -g "$RG" -n api --query "[?properties.active].name" -o tsv
```
Expected: `Hold aborted: api--r3 deactivated, api--r2 keeps 100%`, `rc=0`, no `rel` label left,
and only `api--r2` active. Security's watch item: Azure may refuse to deactivate the **latest**
revision. If it does, record the error: `abort` fails closed (traffic unchanged), and the runbook's
abort step then needs the fallback order (remove the label and the entry first).

## 9. Cleanup (always, even after a stop)

```bash
az group delete -n "$RG" --yes
# Capped re-check (at most 10 min), never an open-ended loop:
for i in $(seq 1 60); do [ "$(az group exists -n "$RG")" = false ] && break; sleep 10; done
az group exists -n "$RG"        # Expected: false. If still true after the cap, record it and re-check by hand.
rm -rf "$APPDIR"; trap - EXIT   # step 2's private dir: both yaml files and 7d's az-nodeact wrapper
rm -f -- ~/drop-entry-keep/drop-entry-api--r1-*.json   # any kept before-state left by step 7 (its sha256 is in the Record)
```

## Cost

A Consumption-plan environment with `--min-replicas 0`, one public sample image, no Log Analytics
(`--logs-destination none`), no registry, no VNet, no database. Expect well under USD 1 for a
1-2 hour session (a few vCPU-seconds while you curl, then scale-to-zero). The resource group is
deleted at the end.

## Record

Paste into the leaf task (`task-api-zero-percent-revision-rollout.md`):
- the date and who ran it;
- (a) and (b) as **holds** or **differs**, with the az output;
- whether step 6 needed the fallback, and the step 7 output (7a api-version, 7b result and the
  P3-A secret check, 7c re-run, 7d refusal, the fail-closed BEFORE / tty / CI checks and the acked re-run, never the kept
  file or its content: only its path and the `DROP_ENTRY_BEFORE_SHA` of each kept file, from the
  `Before-state deleted ... Record DROP_ENTRY_BEFORE_SHA=...` lines);
- the outcome of step 8.

Either "differs" result blocks the first prod labeled run until the code is fixed.
