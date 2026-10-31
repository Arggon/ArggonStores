# MercadoPago order reconcile monitoring (#748c)

Checked-in alert definitions for the `#748` reconcile job. **Do not apply these to Azure
until Gonzalo OK enables `Reconcile:Enabled`** — heartbeat alerts would false-fire while
the job is disabled (default in every environment).

Applying creates Application Insights scheduled-query alert rules. Cost is the Azure
Monitor alert-rule free tier until you exceed included rules; still treat apply as a
spend decision and get Gonzalo OK first. This folder is IaC-only: no pipeline deploys it.

## Multi-replica lease (#1089 P3)

Sweeps take a Postgres session advisory lock (`pg_try_advisory_lock(7481089)` on a
`Pooling=false` lease connection) so overlapping ACA replicas skip instead of N× MP search.
Documented in the runbook (including the advisory-key registry); `Reconcile:Enabled`
stays false until Gonzalo OK.

## Metrics (exported via OTel meter `ArggonStores.MercadoPago.Reconcile`)

| Metric | Meaning |
|---|---|
| `mp.reconcile.sweep` | Counter, tag `result=ok\|error` |
| `mp.reconcile.candidates_found` | Candidates scanned in a successful sweep |
| `mp.reconcile.reconciled` | PendingPayment→Paid successes in a sweep |
| `mp.reconcile.failed` | Verification rejects + MP errors (+ sweep exception) |
| `mp.reconcile.orders_scanned` / `paid` / `verification_rejected` / `mp_errors` | Per-store detail (748b) |
| `mp.reconcile.pending_eligible_gauge` | Last sweep's candidate count |
| `mp.reconcile.last_sweep_unix` | Heartbeat (unix seconds of last ok/error attempt that finished the try block ok path) |

## Alerts (see `mp-reconcile-alerts.bicep`)

1. **Sweep failure** — `MP reconcile sweep … failed` Error log (or `sweep{result=error}`) sustained.
2. **Heartbeat loss** — no successful sweep log for > 2× `PeriodMinutes`. Enable **only** when `Reconcile:Enabled=true`.
3. **Drift** — `pending_eligible_gauge` high while `reconciled` stays 0 across several sweeps (token revoked / search broken).
4. **DoubleCharge** (#1089 P3) — `AUDIT order-attention-raised` with `raised DoubleCharge` (webhook or reconcile). Default `enableDoubleChargeAlert=true` in the template; still not applied until Gonzalo OK.

### `periodMinutes` → Azure Monitor windows (#1089 P3)

Pass the same value as `Reconcile:PeriodMinutes`. Do **not** edit `evaluationFrequency` / `windowSize` by hand — they are derived:

| `periodMinutes` | evaluationFrequency | heartbeat window (2×) | drift window (4×) |
|---|---|---|---|
| 15 (default) | PT15M | PT30M | PT1H |
| 30 | PT30M | PT1H | PT2H |
| 60 | PT1H | PT2H | PT4H |

Only 15 / 30 / 60 are `@allowed` (Azure Monitor rejects durations like PT60M / PT120M). KQL `bin(...)` uses the same minute value.

## Apply (manual, after enablement OK)

```bash
RG=ArggonStoresProd   # or the non-prod RG once it exists
AI=<app-insights-name>
LAW=<log-analytics-workspace-resource-id>
ACTION=<action-group-resource-id>

az deployment group create -g "$RG" -f infra/monitoring/mp-reconcile-alerts.bicep \
  -p appInsightsName="$AI" logAnalyticsWorkspaceId="$LAW" actionGroupId="$ACTION" \
     periodMinutes=15 enableHeartbeatAlert=true enableDoubleChargeAlert=true
```

Runbook: [`ArggonManager/docs/runbooks/mp-order-reconcile.md`](../../ArggonManager/docs/runbooks/mp-order-reconcile.md).
