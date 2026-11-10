# Dev ACA rehearsal: zero-percent API rollout (#1280)

> **STATUS: PLAN ONLY. NOT RUN. Needs Gonzalo's explicit OK before any step.** It creates and
> deletes Azure resources in a throwaway resource group under his login. It never touches
> `ArggonStoresProd`, the prod Container App, the prod database or DNS.

Purpose (Architect H2, Security re-gate of 05347a77): prove on a real Container App the two
behaviours the harness only simulates, plus the helper's `label`, `shift`, `retire`, `abort`,
`held` and `commit-of` against the real az CLI:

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
- No secrets are involved: a public sample image, no registry credentials, no app secrets.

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
  --revision-suffix r0 -o none
az containerapp update -g "$RG" -n api --revision-suffix r1 --set-env-vars STEP=r1 -o none
az containerapp ingress traffic set -g "$RG" -n api --revision-weight api--r1=100 api--r0=0 -o none
az containerapp revision list -g "$RG" -n api --query "[].{n:name,a:properties.active,w:properties.trafficWeight}" -o table
```
Expected: `api--r0` active at 0 and `api--r1` active at 100. `r0` is the older active revision that
the post-shift clean-up has to deactivate.

## 2. Simulate the AppHost's labeled deploy (the hold)

Apply the exact traffic block the AppHost publishes, then create the new revision with the
recorded commit:
```bash
az containerapp show -g "$RG" -n api -o yaml > app.yaml
# Edit app.yaml: properties.configuration.ingress.traffic must be exactly
#   - revisionName: api--r1
#     weight: 100
#   - latestRevision: true
#     weight: 0
#     label: rel
# and set properties.template.revisionSuffix: r2, plus a template.containers[0].env entry
#   - name: ARGGON_RELEASE_COMMIT
#     value: 1111111111111111111111111111111111111111
az containerapp update -g "$RG" -n api --yaml app.yaml -o none
az containerapp ingress traffic show -g "$RG" -n api -o json
```
Expected: `[{revisionName: api--r1, weight: 100}, {latestRevision: true, weight: 0, label: rel}]`,
and `latestRevisionName` is `api--r2`. **Stop** if ACA rejects the yaml.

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
If it exits 1 with `Could not deactivate api--r1`, (a) does **not** hold: run step 7 (the fallback),
and the code must remove the entry before it deactivates (follow-up before Day C).

## 7. Fallback: remove the traffic entry, then deactivate (only if step 6 failed)

Architect H3 rules: GET and PATCH with `az rest` at the **same pinned api-version**, assert the
entry before touching it, and prove that nothing but that one traffic entry changed.
```bash
PREV=api--r1
API=2024-03-01                                   # pinned; the GET and the PATCH both use it
ID=$(az containerapp show -g "$RG" -n api --query id -o tsv)
URL="https://management.azure.com${ID}?api-version=${API}"
snap() { # $1 = prefix: the app at $API, the active revisions, the hostname bindings
  az rest --method get --url "$URL" -o json > "$1.app.json"
  az containerapp revision list -g "$RG" -n api --query "sort([?properties.active].name)" -o json > "$1.active.json"
  az containerapp hostname list -g "$RG" -n api -o json | jq -S 'sort_by(.name)' > "$1.hosts.json"
}
rest_of() { jq -S '{configuration: (.properties.configuration | del(.ingress.traffic)), template: .properties.template, latestRevisionName: .properties.latestRevisionName}' "$1"; }
snap before

# Assert before the PATCH: exactly one entry names $PREV, at weight 0 with no label; the rest sum to 100.
jq -e --arg p "$PREV" '.properties.configuration.ingress.traffic as $t
  | ([$t[] | select(.revisionName == $p)] | length == 1)
  and ([$t[] | select(.revisionName == $p)][0] | .weight == 0 and ((.label // "") == ""))
  and (([$t[] | select(.revisionName != $p) | .weight] | add) == 100)' before.app.json \
  && echo "assert ok" || echo "STOP: entry/weights not as expected; do not run the PATCH"
```
Continue **only if** that printed `assert ok`:
```bash
# PATCH: the ingress object from the SAME GET with only that entry filtered out.
jq --arg p "$PREV" '{properties: {configuration: {ingress: (.properties.configuration.ingress | .traffic |= map(select(.revisionName != $p)))}}}' before.app.json > patch.json
az rest --method patch --url "$URL" --body @patch.json -o none
until [ "$(az rest --method get --url "$URL" --query properties.provisioningState -o tsv)" = Succeeded ]; do sleep 5; done
snap after

# Prove nothing else changed.
diff <(rest_of before.app.json) <(rest_of after.app.json) && echo "configuration (minus traffic), template, latestRevisionName unchanged"
diff before.active.json after.active.json && echo "active revisions unchanged (no new revision)"
diff before.hosts.json after.hosts.json && echo "hostname bindings unchanged"
diff <(jq -S --arg p "$PREV" '.properties.configuration.ingress.traffic | map(select(.revisionName != $p))' before.app.json) \
     <(jq -S '.properties.configuration.ingress.traffic' after.app.json) && echo "traffic = before minus $PREV"

az containerapp revision deactivate -g "$RG" -n api --revision "$PREV" -o none && echo deactivated
```
Expected output, in order:
- `assert ok`;
- the four "unchanged" / "traffic = before minus api--r1" lines;
- `deactivated`.

On prod, this proves that `customDomains`, secrets (by name), registries, the template and the
bindings survive. **Stop** (do not deactivate) if the assert fails or any diff prints a line. The
prod fallback then needs a different method, decided with the Architect. On prod the same block
runs with `RG=ArggonStoresProd` and `PREV=<prev>`, and only with Gonzalo's OK.

## 8. `abort` on a new hold: proves (a) on the latest revision

```bash
# As in step 2: traffic [{api--r2: 100}, {latestRevision: true, weight: 0, label: rel}], suffix r3.
az containerapp update -g "$RG" -n api --yaml app-r3.yaml -o none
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
az group exists -n "$RG"        # Expected: false (deletion takes a few minutes; re-check)
rm -f app.yaml app-r3.yaml before.*.json after.*.json patch.json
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
- whether step 7 was needed and its diff result;
- the outcome of step 8.

Either "differs" result blocks the first prod labeled run until the code is fixed.
