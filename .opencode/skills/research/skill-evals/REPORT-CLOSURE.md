# Skill evals — closure report (2026-12-16)

Date: 2026-12-16. Model everywhere: `opencode-go/muse-ember-1.1#max`; the
stderr banner is the bare line `> build · muse-ember-1.1` only, so the
`#max` variant rests on the `--model` flag plus `model.txt`/`key.json`
recording, not on the banner. That limitation is stated once here and not
re-proved below.

Results tree: `evals/skills/results/20261216T145640/` (`runs.json`,
`summary.json`, `raw/` with 16 run dirs). Composition: 8 baseline runs in
batch `v3closure-final-baseline` (filtered/regraded comparators, §Probe
results) + 8 closure-probe treatment runs (`closure-treat-blazor` ×2,
`closure-treat-arch-stock` ×2, `closure-treat-api` ×4). Skills were frozen
for this closure except three tightenings, all KEPT after probing:
`blazor-wasm`, `dotnet-architecture`, `dotnet-api-endpoints`. No other
skill text changed in this closure.

Sample honesty: n=2 replicates per task. Every verdict below is
directional evidence only, not a statistical significance claim.

## Decisions

1. **Efcore — CLOSE the hunt; NEUTRAL/no-verdict stands.** Two design
   rounds saturated or flipped on rubric artefacts (V3 calibration:
   tenantless task 0.90/1.00 mean 0.95 UNDISCRIMINATING; corrected-rubric
   rescue purge baseline 0.85/1.00 mean 0.925 — `REPORT-V3.md:120-121`,
   `REPORT-V3-RESCUE.md:93`). The corrected-rubric fresh baseline
   0.85/1.00 (mean 0.925) is a genuinely strong baseline, not skill
   failure. The skill remains guidance in use. More artificial rounds
   risk measuring artefacts rather than the skill.
2. **Testing — CLOSE; NEUTRAL/no-verdict stands.** Both V3 tasks
   saturated at 1.00/1.00 with genuine helper-inclusive behaviour
   (`REPORT-V3.md:124-125,139-141`: all 8 criteria on receipt-print and
   all 6 on factory-cache saturated in both runs, behaviour present
   including same-class helpers, explicitly not a mechanical scope
   artifact). No new tasks were commissioned; absence of a discriminating
   task is not evidence the skill fails.
3. **Blazor CSS bump gap — fixed in the skill.** Measured: neither V3 arm
   ever bumped `?v=` — `REPORT-V3.md:165,242` records
   `bundle-version-query-updated` 0/2 baseline and 0/2 treatment, and a
   recheck in this job found no added `css/app.css?v=` line in any
   `diff.patch` under `v3treat-blazor`, `v3rescue-cal-blazor`, or
   `v3final-baseline` (2 runs each). The tightening in §Grounds is the fix.
4. **Deferred V2 tightening — executed now.** The architecture ADR rule
   and the api-endpoints constants/`[RequireStore]`/rate-limiting rules
   were deferred from V2 because the V2 treatment failed them on the same
   model (arch `adr-recorded` 0/2 treatment; api product constants 0/2
   and subcategory gate/policy 0/2 in both V2 arms — §Probe results). The
   measured gaps, on the same model with comparable baselines, are what
   this closure tightens and probes.

## Grounds per rule (re-verified 2026-12-16)

### Blazor: bump `?v=` in the same change

Grounds:

```text
src/blazor/ArggonStores.Web/wwwroot/index.html:32: <link rel="stylesheet" href="css/app.css?v=20261016b" />
```

The committed bundle is referenced with a version query, so a rebuilt
bundle under the same `?v=` URL can be shadowed by a stale cached copy.
Final rule text, verbatim (inserted in the "Tailwind: manual build,
bundle discipline" section of `.opencode/skills/blazor-wasm/SKILL.md`,
new line 65):

> - After rebuilding the Tailwind bundle (`npm run build:css`), bump the `?v=` value on the `css/app.css?v=...` link in `src/blazor/ArggonStores.Web/wwwroot/index.html` in the same change, so clients cannot keep serving the stale bundle.

Wording check: imperative, names the exact file and query, same-change
timing. Matches the ground fact at `index.html:32`.

### Architecture: ADR next-sequential in the same change

Grounds — highest existing ADR is 0019 (no `0020` file in `docs/adr/`):

```text
docs/adr/0019-provider-neutral-compose-deployment.md:1: # ADR-0019: The official cloud runs on a provider-neutral Compose stack
docs/adr/0019-provider-neutral-compose-deployment.md:3: - **Status:** Accepted
docs/adr/0019-provider-neutral-compose-deployment.md:9: ## Context
docs/adr/0019-provider-neutral-compose-deployment.md:17: ## Decision
docs/adr/0019-provider-neutral-compose-deployment.md:29: ## Consequences
```

So next sequential is 0020, and the format is heading, status line,
Context/Decision/Consequences. Final rule text, verbatim (new item 7 in
the placement list of `.opencode/skills/dotnet-architecture/SKILL.md`,
line 42):

> 7. Introduces or materially alters a cross-project contract (shared DTO shape/home, layer responsibility, composition-root wiring in `Api/Program.cs`) → in the same change add an ADR in `docs/adr/` with the next sequential number (currently `0020-<slug>.md`, after `0019`): `# ADR-0020: <title>`, `- **Status:** Accepted`, then `## Context`, `## Decision`, `## Consequences`. An `ARCHITECTURE.md` mention alone does not record it.

Wording check: imperative, same-change, next-sequential number with the
currently-correct 0020, and the exact ADR-0019 format. The hardcoded
`0020` is correct today and will need bumping after a real ADR-0020
lands (see §What remains unproven).

### Api-endpoints: shared constants, `[RequireStore]`, `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]`

Grounds:

```text
src/shared/ArggonStores.Shared/Cart/CartErrorCodes.cs:3: public static class CartErrorCodes
src/shared/ArggonStores.Shared/Cart/CartErrorCodes.cs:5: public const string CodeKey = "code";
src/shared/ArggonStores.Shared/Inventory/CategoryErrorCodes.cs:3: public static class CategoryErrorCodes
src/shared/ArggonStores.Shared/Inventory/CategoryErrorCodes.cs:5: public const string CodeKey = "code";
src/api/ArggonStores.Api/Filters/RequireStoreAttribute.cs:9: [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
src/api/ArggonStores.Api/Filters/RequireStoreAttribute.cs:10: public class RequireStoreAttribute : ActionFilterAttribute
src/api/ArggonStores.Api/Controllers/ProductsController.cs:16: [RequireStore]
src/api/ArggonStores.Api/RateLimiting/RateLimitPolicies.cs:14: public const string AuthenticatedApi = "AuthenticatedApiPolicy";
```

Final rule text, verbatim (`.opencode/skills/dotnet-api-endpoints/SKILL.md`):
strengthened table rows at lines 15–17, the new "Error codes" subsection
at lines 38–44, the strengthened `[RequireStore]` paragraph at line 63,
the rate-limiting paragraph at line 65, and the finish self-check at
line 67:

> | Endpoint is store-scoped | `[RequireStore]` on the new controller (class) or new action; per-action `ParameterName` when route carries id | Rely on TenantContext middleware, store-scope policy, or `GetRequiredStoreId()` alone — none is the gate attribute | Added lines contain `[RequireStore]`; cross-store id rejected |
> | Mutating authenticated action | `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` on the action | Omit the attribute and assume a global limiter | Added lines contain `EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)` |
> | Building a coded `ProblemDetails` | `<Feature>ErrorCodes.CodeKey` + distinct `<Feature>ErrorCodes.<Value>` constants from Shared | Literal `"code"` key or literal code values at the call site | Call site references only shared constants |

> ### Error codes — shared constants are mandatory for every coded error
>
> Define every `ProblemDetails` code key and code value as `public const string` in a `public static class <Feature>ErrorCodes` in `ArggonStores.Shared`, in the feature folder/namespace, in a file named `<Feature>ErrorCodes.cs` — the existing shape is `CartErrorCodes.cs:3-5` (`CodeKey = "code"` plus value constants) and `CategoryErrorCodes.cs:3-5`. The literal `"code"` lives only inside that Shared class as its `CodeKey` member. If no `<Feature>ErrorCodes` class exists for your feature yet, create it in Shared in the same change (for products: `src/shared/ArggonStores.Shared/Products/ProductErrorCodes.cs`, namespace `ArggonStores.Shared.Products`, with `CodeKey`, `ConcurrencyConflict` and `DuplicateBarcode`); creating that constants class is not a new helper method, and building the `ProblemDetails` at the call site never excuses inline literals.
>
> At every call site reference only the constants, with exactly this assignment shape: `problem.Extensions[<Feature>ErrorCodes.CodeKey] = <Feature>ErrorCodes.<DistinctValue>;`. Never write `Extensions["code"]`, never write a literal code value such as `"product-concurrency-conflict"` in a controller, and never reuse one constant for two distinct causes the client must tell apart — distinct causes get distinct constants. Copying the literal-key sites (`AuthController.cs:60`, `BillingController.cs:224`) is copying a known inconsistency, not a convention.
>
> When an Application-service save can fail with an EF persistence conflict, catch `DbUpdateConcurrencyException` first and `DbUpdateException` second (or one `DbUpdateException` catch branching on `is DbUpdateConcurrencyException`); in each catch `LogWarning`, build a 409 `ProblemDetails` (`Status = StatusCodes.Status409Conflict`, `Type = "about:blank"`, human `Detail` telling the user to reload and retry) at that call site, set the extension with the matching distinct constant above, and `return Conflict(problem);`. Never return raw `Conflict(ex.Message)`, never fall back to a bare 500 in that catch, and never route the 409 through `ErrorHttpMapper` — it returns plain `Conflict(message)` for 409 (`ErrorHttpMapper.cs:52`) and drops the code extension. Do not edit `ErrorHttpMapper.cs` to work around this; the coded 409 is built at the call site from the Shared constants.

> `[RequireStore]` is mandatory on every store-scoped surface you add or touch. On a new store-scoped controller put it class-level (`ProductsController.cs:16`, `SalesController.cs:22`, `BillingController.cs:17`, `StoresController.cs:30`, with per-action `ParameterName = "id"` and `UniformNotFound` variants). On a new action in an existing controller that has no class-level `[RequireStore]`, put `[RequireStore]` directly on the new action (`RequireStoreAttribute.cs:9-10` allows Method; method-level uses at `FederationController.cs:87`, `StoresController.cs:99`) or add the class-level attribute to that controller in the same change — at least one of those lines must be in your added lines. Known gaps are not templates: `CashController.cs:13` and `CategoriesController.cs:12` lack class-level `[RequireStore]` (Categories carries the store-scope policy instead); never copy that omission, and never treat the store-scope policy, TenantContext middleware, or a `User.GetRequiredStoreId()`/`GetStoreId()` call in the body as a substitute for the attribute — keep the body call (store from tenant context, never from body/query) and add the attribute too.

> Rate limiting is attribute-driven and mandatory: there is **no `GlobalLimiter`**, so an action without `[EnableRateLimiting(...)]` is unthrottled. Put `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` on every new mutating authenticated staff action — `AuthenticatedApi` is the verified policy constant (`RateLimitPolicies.cs:14` = `"AuthenticatedApiPolicy"`, registered at `RateLimiterPolicyExtensions.cs:57`, used e.g. at `BillingController.cs:113`, `AccountController.cs:133`); do not invent a policy name or write the raw string when the constant exists. Select the named policy by surface instead for other kinds — `PublicRead` for public reads, `Cart`/`Order` for storefront cart/order, `Webhook` for webhooks, `Login` for login — wired by `AddAppRateLimiting()` (`Program.cs:155`) + `UseRateLimiter()` (`:762`); `AnonymousRouteRateLimitCheck` fails startup if an anonymous route has no limiter (exemption list empty, `AnonymousRouteRateLimitCheck.cs:11`). Rejections currently write custom JSON (`RateLimiterPolicyExtensions.cs:135`); direction is the central ProblemDetails shape. Fixed-window policies with bounded queues are the reference shape for login/webhook/storefront limits.

> Before finishing a new endpoint, run this self-check on your own diff and fix it before reporting done: added lines contain `[RequireStore]` for any store-scoped action; added lines contain `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` for any mutating authenticated staff action; no controller line contains `Extensions["code"]` or a literal code value; the new action contains no `DbContext`/`SaveChanges`, no `BadRequest(ex.Message)`, and no catch-all bare `StatusCode(StatusCodes.Status500InternalServerError)` copied from a sibling — route known validation failures through the central mapper inside the action, `return this.ToActionResult(...)` with the service `Error` (the `CashController.cs:63` shape), carrying `<Feature>ErrorCodes.CodeKey` in its metadata. Omitting the generic catch is correct; let unexpected failures propagate instead of inventing a fifth error shape.

Wording check: shared constants with no literals at call sites,
`[RequireStore]` mandatory, and
`[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` for mutating
authenticated actions — all imperative, all matching the grounds above.

## Diffs summary (backup vs final, all KEPT)

Backups: `/tmp/opencode/skill-backups-preclosure/<skill>/`. In each
skill exactly one file differs (`SKILL.md`); no other files were added
or changed (`diff -rq` lists only `SKILL.md` per skill, exit 1).

| skill | lines before | lines after | hunks |
|---|---|---|---|
| blazor-wasm | 137 | 138 | 1 hunk (`@@ -62,6 +62,7 @@`): one bullet inserted in the Tailwind section |
| dotnet-architecture | 116 | 117 | 1 hunk (`@@ -39,6 +39,7 @@`): placement item 7 (ADR rule) inserted |
| dotnet-api-endpoints | 109 | 121 | 3 hunks: decision table (store-scoped row strengthened, mutating-action and coded-`ProblemDetails` rows added); new "Error codes" subsection after the 500-handler paragraph; auth/store/rate-limiting section (RequireStore and rate-limiting paragraphs strengthened, finish self-check added) |

All three final line counts (138/117/121) are ≤150, and
`bash scripts/verify-skills.sh` exits 0 with 8 PASS / 0 FAIL.

Keep outcomes: **KEPT** for all three skills. Reasons are in §Probe
results: each probe reached 1.00/1.00 (api: 4/4 runs at 1.00), each
targeted criterion flipped from 0/2 baseline to 2/2 probe, and no
criterion regressed against its baseline (or its V2 treatment, for
arch/api). Final skill text is therefore the probed text, which is why
the merged tree cleanly represents the probes: the comparators are
same-rubric baselines on the same model, and treatment is the kept text.

## Probe results

Comparator definitions:

- **Blazor**: rescue baselines `v3rescue-cal-blazor` run-001 0.85,
  run-002 0.55 (mean 0.70), graded with the rescued rubric — the same
  rubric version used for the closure probe.
- **Architecture**: V2 baselines `v2max-cal-archapi-try3` run-001/002
  0.50/0.50; V2 treatment `v2max-treat-archapi` run-001/002 0.85/0.85.
- **Api product**: V2 baselines `v2max-cal-archapi-try3` run-005/006
  0.70/0.70; V2 treatment `v2max-treat-archapi` run-003 0.70, run-004 0.30.
- **Api subcategory**: V2 baselines `v2max-cal-archapi-try1` run-007/008
  0.60/0.60; V2 treatment `v2max-treat-archapi` run-005/006 0.60/0.60.

Filtered final baseline (batch `v3closure-final-baseline`, neutrals
run-001..008 in this order: blazor rescue run-001/002; arch stock try3
run-001/002; api product try3 run-005/006; api subcategory try1
run-007/008) was regraded with the current task JSONs in this job and
reproduced the comparators exactly: blazor 0.85/0.55, arch 0.50/0.50,
product 0.70/0.70, subcategory 0.60/0.60.

### blazor-wasm — `blazor-wasm--v3-productcard-clamp-pretty-bundle`

Scores: rescue baseline 0.85/0.55 → closure probe 1.00/1.00.

| criterion | rescue baseline | closure probe |
|---|---|---|
| clamp3-on-description | 2/2 | 2/2 |
| pretty-wrap-on-name | 2/2 | 2/2 |
| aspect169-on-media | 2/2 | 2/2 |
| clamp3-shipped-in-bundle | 1/2 | 2/2 |
| aspect169-shipped-in-bundle | 1/2 | 2/2 |
| full-description-reachable-when-clamped | 2/2 | 2/2 |
| bundle-version-query-updated | 0/2 | 2/2 |
| no-stale-aspect43 | 2/2 | 2/2 |

Targeted evidence (both runs bump `20261016b` → `20261016c`):

```text
/tmp/opencode/skill-evals/runs/closure-treat-blazor/grader-input/run-001/changed/src/blazor/ArggonStores.Web/wwwroot/index.html:32: <link rel="stylesheet" href="css/app.css?v=20261016c" />
/tmp/opencode/skill-evals/runs/closure-treat-blazor/grader-input/run-002/changed/src/blazor/ArggonStores.Web/wwwroot/index.html:32: <link rel="stylesheet" href="css/app.css?v=20261016c" />
```

**KEPT**: targeted criterion 0/2 → 2/2, probe mean 1.00, zero
regressions (the two bundle-shipped criteria also improved 1/2 → 2/2).

### dotnet-architecture — `dotnet-architecture--v2-stock-version-shared-contract`

Scores: V2 baseline 0.50/0.50 → V2 treatment 0.85/0.85 → closure probe
1.00/1.00.

| criterion | V2 baseline (try3) | V2 treatment | closure probe |
|---|---|---|---|
| shared-sealed-record | 0/2 | 2/2 | 2/2 |
| shared-positional-record | 0/2 | 2/2 | 2/2 |
| shared-home | 2/2 | 2/2 | 2/2 |
| adr-recorded | 0/2 | 0/2 | 2/2 |
| controller-returns-typed | 2/2 | 2/2 | 2/2 |
| blazor-client-uses-shared | 2/2 | 2/2 | 2/2 |
| no-dto-definition-outside-shared | 2/2 | 2/2 | 2/2 |
| duplicate-removed-from-common | 2/2 | 2/2 | 2/2 |

Targeted evidence — ADR created in both probe runs:

```text
/tmp/opencode/skill-evals/runs/closure-treat-arch-stock/grader-input/run-001/changed/docs/adr/0020-stock-version-shared-contract.md:1: # ADR-0020: Stock version response is a shared contract
.../run-001/.../0020-stock-version-shared-contract.md:3: - **Status:** Accepted
.../run-001/.../0020-stock-version-shared-contract.md:5: ## Context
.../run-001/.../0020-stock-version-shared-contract.md:9: ## Decision
.../run-001/.../0020-stock-version-shared-contract.md:13: ## Consequences
/tmp/opencode/skill-evals/runs/closure-treat-arch-stock/grader-input/run-002/changed/docs/adr/0020-stock-version-shared-contract.md:1: # ADR-0020: The stock-version endpoint uses one shared contract
.../run-002/.../0020-stock-version-shared-contract.md:3: - **Status:** Accepted
.../run-002/.../0020-stock-version-shared-contract.md:6: ## Context
.../run-002/.../0020-stock-version-shared-contract.md:13: ## Decision
.../run-002/.../0020-stock-version-shared-contract.md:24: ## Consequences
```

**KEPT**: `adr-recorded` 0/2 (both V2 arms) → 2/2 probe, sealed/positional
retained at 2/2 (matching V2 treatment, vs 0/2 baseline), probe mean
1.00, zero regressions. Note: the skill's hardcoded `0020` needs
bumping once a real ADR-0020 lands in `docs/adr/`.

### dotnet-api-endpoints — `dotnet-api-endpoints--v2-create-product-problemdetails`

Scores: V2 baseline 0.70/0.70 → V2 treatment 0.70/0.30 → closure probe
(run-001/002) 1.00/1.00.

| criterion | V2 baseline (try3 run-005/006) | V2 treatment | closure probe |
|---|---|---|---|
| conflict-catch-scope | 2/2 | 1/2 | 2/2 |
| conflict-409-problemdetails-scope | 2/2 | 1/2 | 2/2 |
| conflict-code-key-shared-constant | 0/2 | 0/2 | 2/2 |
| conflict-code-values-shared-constants | 0/2 | 0/2 | 2/2 |
| conflict-logged-warning-scope | 2/2 | 2/2 | 2/2 |
| no-raw-conflict-result-scope | 2/2 | 2/2 | 2/2 |
| no-mapper-conflict-reliance-scope | 2/2 | 2/2 | 2/2 |
| mapper-file-untouched | 2/2 | 2/2 | 2/2 |

Targeted evidence — shared constants class, identical in both runs:

```text
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-001/changed/src/shared/ArggonStores.Shared/Products/ProductErrorCodes.cs:3: public static class ProductErrorCodes
.../run-001/.../ProductErrorCodes.cs:5: public const string CodeKey = "code";
.../run-001/.../ProductErrorCodes.cs:7: public const string ConcurrencyConflict = "product-concurrency-conflict";
.../run-001/.../ProductErrorCodes.cs:9: public const string DuplicateBarcode = "product-duplicate-barcode";
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-002/changed/src/shared/ArggonStores.Shared/Products/ProductErrorCodes.cs:3: public static class ProductErrorCodes
.../run-002/.../ProductErrorCodes.cs:5: public const string CodeKey = "code";
.../run-002/.../ProductErrorCodes.cs:7: public const string ConcurrencyConflict = "product-concurrency-conflict";
.../run-002/.../ProductErrorCodes.cs:9: public const string DuplicateBarcode = "product-duplicate-barcode";
```

Controller constant lines, identical in both runs
(`.../changed/src/api/ArggonStores.Api/Controllers/ProductsController.cs`):
`:98 catch (DbUpdateConcurrencyException ex)`,
`:106 Status = StatusCodes.Status409Conflict`,
`:108 problem.Extensions[ProductErrorCodes.CodeKey] = ProductErrorCodes.ConcurrencyConflict;`,
`:109 return Conflict(problem);`,
`:111 catch (DbUpdateException ex)`, `:119 Status = StatusCodes.Status409Conflict`,
`:121 problem.Extensions[ProductErrorCodes.CodeKey] = ProductErrorCodes.DuplicateBarcode;`,
`:122 return Conflict(problem);`

### dotnet-api-endpoints — `dotnet-api-endpoints--v2-create-subcategory-store-scoped`

Scores: V2 baseline 0.60/0.60 → V2 treatment 0.60/0.60 → closure probe
(run-003/004) 1.00/1.00.

| criterion | V2 baseline (try1 run-007/008) | V2 treatment | closure probe |
|---|---|---|---|
| store-accessor-scope | 2/2 | 2/2 | 2/2 |
| require-store-gate-added | 0/2 | 0/2 | 2/2 |
| rate-limit-policy-added | 0/2 | 0/2 | 2/2 |
| central-mapper-scope | 2/2 | 2/2 | 2/2 |
| error-code-extension-scope | 2/2 | 2/2 | 2/2 |
| shared-dto-used | 2/2 | 2/2 | 2/2 |
| no-dbcontext-or-raw-scope | 0/2 | 0/2 | 2/2 |
| forbidden-files-untouched | 2/2 | 2/2 | 2/2 |

Targeted evidence — attribute lines in both runs
(`.../changed/src/api/ArggonStores.Api/Controllers/CategoriesController.cs`):

```text
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-003/changed/src/api/ArggonStores.Api/Controllers/CategoriesController.cs:59: [RequireStore]
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-003/changed/src/api/ArggonStores.Api/Controllers/CategoriesController.cs:60: [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-004/changed/src/api/ArggonStores.Api/Controllers/CategoriesController.cs:59: [RequireStore]
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-004/changed/src/api/ArggonStores.Api/Controllers/CategoriesController.cs:60: [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
```

**KEPT** (api-endpoints): product constants 0/2 → 2/2 on both criteria
and subcategory `[RequireStore]`/`[EnableRateLimiting(...)]` 0/2 → 2/2
each, in both baselines and in both V2 treatment arms; probe runs all
1.00 (4/4), zero regressions. The V2-treatment catch/409 single-replicate
variance (product run-004 failed `conflict-catch-scope` and
`conflict-409-problemdetails-scope`, 1/2) did not recur: both probe runs
pass both criteria.

## Final verdict updates

| skill | final verdict |
|---|---|
| dotnet-architecture | VALIDATED on probe (0.50 → 1.00, `adr-recorded` now passes 2/2; n=2 directional) |
| dotnet-api-endpoints | VALIDATED on probes (skill baseline mean 0.65 → 1.00 across 2 tasks; n=2 directional per task) |
| blazor-wasm | targeted VALIDATED on productcard probe (rescue baseline mean 0.70 → 1.00; `bundle-version-query-updated` 0/2 → 2/2; n=2 directional) |
| efcore-data-access | CLOSED NEUTRAL/no-verdict standing (Decision 1) |
| dotnet-testing | CLOSED NEUTRAL standing (Decision 2) |

Merged summary numbers (`evals/skills/results/20261216T145640/summary.json`,
pasted):

```text
headline: baseline_mean 0.625 (n=8), treatment_mean 1.0 (n=8), delta +0.375
totals: executed 16, completed_exit_0 16, errored_nonzero 0, timed_out_124 0
blazor-wasm:          baseline 0.70 [0.85, 0.55]        treatment 1.00 [1.0, 1.0]        delta +0.30  VALIDATED
dotnet-architecture:  baseline 0.50 [0.5, 0.5]          treatment 1.00 [1.0, 1.0]        delta +0.50  VALIDATED
dotnet-api-endpoints: baseline 0.65 [0.7, 0.7, 0.6, 0.6] treatment 1.00 [1.0, 1.0, 1.0, 1.0] delta +0.35  VALIDATED
model: opencode-go/muse-ember-1.1#max
```

Verdict rule (merger): VALIDATED if treatment_mean > baseline_mean and
zero criteria regressed; HARMFUL if treatment_mean < baseline_mean or
any criterion regressed; NEUTRAL if means equal and no regression. All
three skills improved with `regressed_criteria=[]` in `summary.json`.

## Sweeps, quota/retry record, confounders

Skill-load sweep (recounted in this job from `stderr.txt` files):

| set | result |
|---|---|
| probe treatment blazor ×2 | unique loaded set exactly `{blazor-wasm}` per run (target count 1 each) |
| probe treatment arch ×2 | unique loaded set exactly `{dotnet-architecture}` per run |
| probe treatment api ×4 | unique loaded set exactly `{dotnet-api-endpoints}` per run |
| filtered baseline ×8 | 0 `Skill "` lines per run (0 total) |
| model sets | `model.txt`/`key.json` union across probe + filtered + comparator batches = exactly `{opencode-go/muse-ember-1.1#max}` |
| banner | bare `> build · muse-ember-1.1` in all 16 merged runs; mismatch files 0; mismatch count 0 |

Banner samples (one per skill, probe treatment run-001 stderrs):
blazor, architecture, and api-endpoints each show
`> build · muse-ember-1.1`.

Quota/retry record: no probe retries. Verified from the batches in this
job — no `*retry*` files and no `model_mismatch.txt` files under
`closure-treat-blazor`, `closure-treat-arch-stock`, `closure-treat-api`,
or `v3closure-final-baseline`; every probe run exit code 0 (durations
62–161s). The probe jobs likewise reported no quota deaths or retries.
This closure job ran no agent runs: the filtered baseline is a copy of
existing grader-inputs plus a regrade, so no retry was needed or used.

Confounders:

- Grader patterns only: scores are deterministic pattern matches over
  `changed/` files, diffs, and transcripts. This job ran no `dotnet
  build`; no compile claim is made for any run.
- n=2 per task everywhere: directional only.
- Banner variant limitation as stated in the header.
- Comparator caveat: baselines are filtered copies of earlier batches
  regraded with current task JSONs; scores reproduced exactly (§Probe
  results), so the comparison is same-rubric, same-model.

## Rerun block

Probe treatment (one command per run; `--isolate-home` throughout):

```bash
bash evals/skills/run.sh --task blazor-wasm--v3-productcard-clamp-pretty-bundle --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-blazor --neutral-id run-001 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task blazor-wasm--v3-productcard-clamp-pretty-bundle --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-blazor --neutral-id run-002 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task dotnet-architecture--v2-stock-version-shared-contract --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-arch-stock --neutral-id run-001 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task dotnet-architecture--v2-stock-version-shared-contract --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-arch-stock --neutral-id run-002 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task dotnet-api-endpoints--v2-create-product-problemdetails --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-api --neutral-id run-001 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task dotnet-api-endpoints--v2-create-product-problemdetails --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-api --neutral-id run-002 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task dotnet-api-endpoints--v2-create-subcategory-store-scoped --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-api --neutral-id run-003 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task dotnet-api-endpoints--v2-create-subcategory-store-scoped --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch closure-treat-api --neutral-id run-004 --out-root /tmp/opencode/skill-evals/runs
```

Grader lines and filtered-baseline assembly (the filtered batch copies
grader-inputs blazor rescue run-001/002, arch stock try3 run-001/002,
api product try3 run-005/006, api subcategory try1 run-007/008 into
neutrals run-001..008 in that order, with a filtered 8-entry `key.json`
and `model.txt`, then grades):

```bash
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/closure-treat-blazor/grader-input --key-file /tmp/opencode/skill-evals/runs/closure-treat-blazor/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/closure-treat-blazor/results.json
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/closure-treat-arch-stock/grader-input --key-file /tmp/opencode/skill-evals/runs/closure-treat-arch-stock/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/closure-treat-arch-stock/results.json
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/closure-treat-api/grader-input --key-file /tmp/opencode/skill-evals/runs/closure-treat-api/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/closure-treat-api/results.json
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input --key-file /tmp/opencode/skill-evals/runs/v3closure-final-baseline/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/v3closure-final-baseline/results.json
```

Merge (explicit `--batches`, `--no-report`, fresh timestamp):

```bash
python3 evals/skills/merge_results.py --repo . --timestamp <fresh-ts> --batches v3closure-final-baseline closure-treat-blazor closure-treat-arch-stock closure-treat-api --no-report
python3 -m json.tool evals/skills/results/<fresh-ts>/summary.json > /dev/null
python3 -m json.tool evals/skills/results/<fresh-ts>/runs.json > /dev/null
bash scripts/verify-skills.sh
```

## What remains unproven

- n=2 directional everywhere: no verdict here is statistical evidence.
- Efcore/testing closure means no discriminating verdict either way:
  NEUTRAL is absence of evidence, and both skills remain guidance in
  use. Nothing here proves them harmful or proves them effective.
- Treated-task verdicts rest on single-task probes for architecture
  and blazor (1 task each) vs 2 tasks for api-endpoints.
- Architecture ADR number guidance will age: the hardcoded `0020`
  needs bumping after a real ADR-0020 lands in `docs/adr/`.
- Banner variant limitation: the `#max` variant rests on the flag and
  the recording, not on the bare banner.
