# MercadoPago order reconcile job

Background reconciliation job (`src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs`) that checks pending Mercado Pago orders against the Mercado Pago API when webhooks are delayed or missed.

- **Feature flag:** `Reconcile:Enabled` defaults to **`false`**. Whether production runs the job is the decision of the platform owner, and `compose/production/app.env.example` has it on: every release of the production stack ships it enabled.
- **Webhook recovery:** for failed webhook inbox items, see [`requeue-failed-webhook-event.md`](requeue-failed-webhook-event.md).

## Alerts

`GET` and `HEAD` on `/health/reconcile` give the verdict of the job. `HEAD` answers the status code of `GET` and no body. The route is anonymous and needs no token. Turning the job on in production is the decision of the platform owner. While the job is off, the route answers `disabled`, unless a double charge was raised.

| HTTP status | `status` | Meaning |
|---|---|---|
| 200 | `ok` | The job runs and no alert holds. |
| 200 | `disabled` | The job is off and no double charge was raised. |
| 503 | `alert` | At least one alert holds. `alerts` names each one. |
| 503 | `error` | The API could not read the state. The reason is in the API logs. |

The body starts with `status`. It also carries `alerts`, `periodMinutes`, `windowMinutes`, `lastOkAtUtc`, `lastErrorAtUtc` and `driftSweeps`. It carries no order count, no store and no exception text.

`P` is `Reconcile:PeriodMinutes`, with a minimum of 1 minute. The window is `2P`.

| Alert | Rule | Holds while the job is off | Clears when |
|---|---|---|---|
| `sweep_failure` | A sweep ended with an error less than `2P` ago. | Never | `2P` pass without another failed sweep. |
| `heartbeat` | No sweep ended well in the last `2P`. The start of the process counts as a sweep that ended well. | Never | A sweep ends well. |
| `drift` | The last three sweeps that ended well each found candidates, failed on at least one and reconciled none. | Never | A sweep that ends well reconciles an order, fails on nothing or finds no candidate. |
| `double_charge` | An order raised a double charge less than `2P` ago. | Always | `2P` pass since the raise. |

Every verdict clears on its own when its condition ends. Nothing needs a reset.

`drift` needs a failure and not candidates alone. Earlier definitions of the alert counted candidates without reconciliation. An unpaid checkout stays a candidate for up to `Reconcile:MaxPendingAgeDays` without any error. That rule would hold all day for a store with abandoned checkouts.

### Where the state lives

The table `MercadoPagoReconcileStates` keeps the time of the last sweep that ended well, the time of the last failed sweep and the number of sweeps in a row that made no progress. The state lives in the database and not in the memory of the API, because between `stage` and `cutover` the blue and the green API both run the job and race for the advisory lease. The colour that loses the lease records nothing, so its memory would report a lost heartbeat while the job runs well on the other colour.

### Attach a reader

1. Point a monitor at `https://<api-origin>/health/reconcile`.
2. Make it alert on any status other than 200.
3. Poll at an interval of `P` or less.

The reader sees an alert at most one interval after the verdict flips.

### See the heartbeat alert on a local stack

The API of `docker-compose.yml` runs as `Production` and refuses to start while the web origin is not `https`. Use two files that you do not commit.

1. Create `.env` next to `docker-compose.yml`. The web origin can be any `https` address here, because this stack only serves the route.

   ```
   JWT_SECRET=<32 random characters or more>
   PUBLIC_WEB_ORIGIN=https://arggonstores.local
   ```

2. Create `docker-compose.reconcile.yml` next to `docker-compose.yml`. It turns the job on with a period of one minute.

   ```yaml
   services:
     api:
       environment:
         Reconcile__Enabled: "true"
         Reconcile__PeriodMinutes: "1"
   ```

3. Build and start the API and its database from both files.

   ```bash
   docker compose -f docker-compose.yml -f docker-compose.reconcile.yml up -d --build api
   ```

4. Wait for the first sweep. It runs about one minute after the API starts. Ask until `lastOkAtUtc` has a time, and note that time.

   ```bash
   curl -s http://localhost:5000/health/reconcile
   ```

5. Hold the lease from psql in a second terminal and keep the session open. From now on every sweep loses the lease and records nothing.

   ```bash
   docker compose exec postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"'
   ```

   ```sql
   SELECT pg_advisory_lock(7481089);
   ```

6. Ask the verdict again. It turns to 503 with `"alerts":["heartbeat"]` two minutes after the newest `lastOkAtUtc` you saw.

   ```bash
   curl -s -w '\n%{http_code}\n' http://localhost:5000/health/reconcile
   ```

7. Release the lease in the psql session and leave it with `\q`. The next sweep ends well and the verdict returns to 200 on its own.

   ```sql
   SELECT pg_advisory_unlock(7481089);
   ```

8. When you are done, stop the stack and remove its volumes.

   ```bash
   docker compose -f docker-compose.yml -f docker-compose.reconcile.yml down -v
   ```

### Metrics

The `mp.reconcile.*` meters are still exported over OTLP, so the Aspire dashboard keeps showing every sweep.

### Tests

| Alert | Proven by |
|---|---|
| `sweep_failure` | `MercadoPagoReconcileAlertRulesTests`, `MercadoPagoReconcileSweepStateTests` and `ReconcileHealthEndpointTests`. `MercadoPagoReconcileAlertAcceptanceTests` runs the real loop until the endpoint answers 503. |
| `heartbeat` | `MercadoPagoReconcileAlertRulesTests` and `ReconcileHealthEndpointTests`. `MercadoPagoReconcileAlertAcceptanceTests` holds the real lease from a second connection and sees 200 at exactly two periods and 503 one second later. |
| `drift` | `MercadoPagoReconcileAlertRulesTests`, `MercadoPagoReconcileSweepStateTests` and `ReconcileHealthEndpointTests`. `MercadoPagoReconcileAlertAcceptanceTests` runs the real loop with a sweep that finds one candidate, fails on it and reconciles none, and sees `drift` alone after the third sweep. |
| `double_charge` | `MercadoPagoReconcileStateStoreTests` tells a raised double charge from a resolved one. `MercadoPagoReconcileAlertRulesTests` and `ReconcileHealthEndpointTests` cover the alert. |

`MercadoPagoReconcileStateStoreTests` also runs the store as the application role on a migrated database. `MercadoPagoReconcileSweepLockTests` proves that a sweep which loses the lease opens no scope.
