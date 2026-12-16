---
name: efcore-data-access
description: "Applies EF Core and Npgsql data-access rules for ArggonStores. Use when the task says \"add EF query\", \"N+1\", \"new repository method\", \"DbUpdateConcurrencyException\", \"ExecuteUpdate\", \"migration\", or \"tenant query filter\" in PosDbContext, UnitOfWork, or OrderRepository."
---

# EF Core data access

Verified anchors: `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs` (tenant filter :1524, `TenantFilterBypass` :115, `xmin`/`IsRowVersion` e.g. :1360), `Extensions/ServiceCollectionExtensions.cs` (`AddDbContext<PosDbContext>` :65, retry :69, suppressed warning :72), `Repositories/UnitOfWork.cs` (:23 execution strategy), `Repositories/OrderRepository.cs` (split :138, single :230, unmarked export :181-185). Baseline: 117 migrations, 8 `IsRowVersion`, unbounded `ToList`, per-item sale loop in `SaleService.cs:187`.

## Context lifetime: scoped by default, pooling only when proven

- One `DbContext` per short unit-of-work; in web, pin lifetime to the HTTP request (scoped). Never share a context across threads; await before reusing it.
- Keep plain `AddDbContext` (current :65) until a tenant-safe pooled factory is measured on POS-shaped queries. Pool only when performance testing proves a real boost.
- Tenant trap: a pooled instance is reused across requests and `OnConfiguring` runs once, so it cannot carry per-request tenant state. Never set tenant from `OnConfiguring` on a pooled context; inject tenant per rental and test for cross-tenant leak.
- Context pooling is not Npgsql connection pooling. Size `MaxPoolSize`/lifetime in the connection string (`ServiceCollectionExtensions.cs:59`); diagnose pool exhaustion there, not in EF pooling.
- If DI scope does not match the unit-of-work (background work, several units per request), use `IDbContextFactory<T>` and dispose every rented context. Never host EF tools from Blazor WASM (see below).

## Read rules: no-tracking, projection, bounded

- Default reads to `AsNoTracking()`. Tracking is opt-in only when the same entities will be saved. No-tracking skips identity resolution: duplicate rows do not share one instance, so do not rely on reference equality.
- Prefer `Select` projection over `Include` when only a few fields are needed. Project only displayed columns (price, stock) instead of whole tracked entities.
- Use `Include` only when the full related graph is consumed or saved. Prefer explicit loading over lazy loading: lazy loading hides N+1 round-trips.
- Compilation: compiled query delegates are thread-safe across contexts but accept only simple scalar parameters. Compiled models only when startup is measurably slow. Dynamically composed optional-filter queries cannot be precompiled; rewrite as static shapes or do not claim precompilation.
- Every list is bounded: `Pagination` (`MaxPageSize = 100`), `Skip`/`Take`, or a documented export cap. An unbounded `ToListAsync` is a defect (examples at `CategoryRepository.cs:20`, `StorefrontProductRepository.cs:75`).

## Split vs single query

- Two or more collection navigations risk cartesian explosion: choose `AsSplitQuery()` (one query per collection) or `AsSingleQuery()` explicitly per read, as `OrderRepository.cs` already does at :138 and :230.
- Mark the export path too: `GetByCustomerForExportAsync` (:181) includes both collections with no marker — add the chosen marker deliberately, not by global default.
- Split queries lose cross-query consistency: concurrent writes can mix items and payments from different points in time. If consistency matters, wrap in a serializable/snapshot transaction or use a single query and accept the join cost.

## N+1 traps

- No query inside a loop over items. Batch once with `ids.Contains(...)` plus `ToDictionaryAsync`, as `StoreProductPriceResolver.cs:155` does, instead of per-item lookups.
- No lazy navigation access in loops. Load what the loop needs in the initial projection.
- Check materialisation points: `AsEnumerable`, in-memory `GroupBy`/`ToDictionary` after `ToListAsync`, and client evaluation all move work off the database. Project and filter server-side first.

## Concurrency: tokens and one unified handler

- Money/stock rows carry a token: Postgres `xmin` via `Property<uint>("xmin").IsRowVersion()` or a domain `RowVersion` (`IsConcurrencyToken()` second call on inventory, `PosDbContext.cs:1168`). The token adds a WHERE condition on save; untouched rows only match.
- Handle `DbUpdateConcurrencyException` in one shared shape, not four divergent catches (sale, settings, order, cash shift today): catch, read `Entries`, refresh original token values from the database, apply the caller's intended change, retry once or return a conflict derived from database values.
- Tracking queries do not overwrite local unsaved values with database values on re-query. After a failed save, reload explicitly or use a fresh context — do not assume a re-query refreshed stock.
- `ExecuteUpdate`/`ExecuteDelete` bypass the tracker and concurrency tokens: use them only for set-based bulk work where no tracked entity, audit, or token check is required.

## Transactions, savepoints, resiliency

- One `SaveChanges` is atomic by default. Group sale + stock movements in one save or one explicit transaction (`UnitOfWork.ExecuteInTransactionAsync`, 33 call sites).
- With `EnableRetryOnFailure` (:69), a manual `BeginTransactionAsync` outside the execution strategy is incompatible and throws. Always wrap: `Database.CreateExecutionStrategy().ExecuteAsync(() => { BeginTransaction... Commit... })` (pattern at `UnitOfWork.cs:23-30`). Audit stray `BeginTransactionAsync` sites (12 in baseline vs 5 strategy sites).
- Inside an explicit transaction, `SaveChanges` auto-creates a savepoint; on error it rolls back to the savepoint, so earlier valid work can be corrected and retried. Use that for purge/retention loops.
- Retry strategies buffer results internally on top of LINQ buffering (`ToListAsync` under retry loads twice). Measure large exports; stream or batch instead of materialising twice.
- Interceptors: register one reused singleton instance; never `new` an interceptor per context (rebuilds providers, risks tenant confusion). No `AddInterceptors` in `src` today — adding one is a deliberate, reviewed change.

## Bulk writes

- `ExecuteUpdateAsync` computes the new value from the current column server-side (atomic stock increment), no load, no tracker. Guard with the same predicates (`StoreId`, token-equivalent WHERE) you would use in a tracked save, and check the affected row count.
- `ExecuteDeleteAsync` is set-based for purge/retention (`OperationalPurgeRepository` shape). Batch by key range; do not load-and-delete unbounded sets.

## Tenant query filters

- Every store-owned entity joins the central filter in `PosDbContext.cs:1524`; a new table without a filter leaks across stores.
- Trap: `TenantFilterBypass => _tenant is null || _tenant.IsPlatform` (:115) makes a missing tenant match every store. Treat null-tenant construction as a bug for request paths: require tenant supply at construction, restrict bypass to proven platform/background paths, and add a test that fails when the bypass is reached from a store request.
- Required navigations can drop parents when the related row is filtered out by another tenant's filter. Test required-navigation reads across tenants; never answer with `IgnoreQueryFilters` (zero uses today — keep it that way, any use needs a named justification and test).

## Migrations and indexes

- Migrations are snapshot-driven files in source control (`Migrations/`, 117 + snapshot). Add via EF tools from the Infrastructure design-time factory (`PosDbContextFactory.cs`), never from the Blazor WASM startup project.
- Review every scaffolded migration and its snapshot diff. A rename scaffolds as drop+add and loses data: replace with an explicit `RenameColumn`. Check seed-shaped migrations separately.
- Never suppress `PendingModelChangesWarning` blindly. It is ignored at runtime (`ServiceCollectionExtensions.cs:72`) and design time (`PosDbContextFactory.cs:40`), hiding model drift. Remove the suppression; if either site must keep it temporarily, record the pending migration and the removal task in the same change.
- Decide apply path explicitly: startup `MigrateAsync` (`Program.cs:831`) vs bundle for automation vs reviewed SQL script for gated/DBA deployment. One path only.
- Indexes: composite order decides usable prefixes — put `StoreId` first for store-scoped queries so the prefix serves store-only filters. Use partial/filtered indexes for subset uniqueness (nullable store-scoped keys) to keep null rows from blocking each other.

## No EF in Blazor WASM

- `src/blazor/ArggonStores.Web` is a standalone WASM client: no EF Core, Npgsql, `DbContext`, or design-time factory there. Data arrives only through the authenticated API (`ApiClient`/`CustomerHttpService`). Never make the WASM project the EF tools startup project.

## Before / after

Before: tracked, unbounded, N+1-prone read

```csharp
var products = await _context.Products.Include(p => p.Category).ToListAsync(ct);
foreach (var product in products)
{
    var price = await _context.StoreProductPrices
        .FirstOrDefaultAsync(x => x.ProductId == product.Id, ct);
}
```

After: one bounded no-tracking projection, batched prices

```csharp
var rows = await _context.Products
    .AsNoTracking()
    .Select(p => new ProductRow(p.Id, p.Name, p.Category.Name))
    .Skip(Pagination.ToSkip(page, pageSize))
    .Take(Pagination.Normalize(page, pageSize).PageSize)
    .ToListAsync(ct);
var prices = await _context.StoreProductPrices
    .Where(x => x.StoreId == storeId && ids.Contains(x.ProductId))
    .ToDictionaryAsync(x => x.ProductId, x => x.Price, ct);
```

Before: manual transaction outside the retry strategy

```csharp
await using var tx = await _context.Database.BeginTransactionAsync(ct);
await SaveSaleAsync(ct);
await tx.CommitAsync(ct);
```

After: replay the whole unit through the execution strategy

```csharp
await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
{
    await using var tx = await _context.Database.BeginTransactionAsync(ct);
    await SaveSaleAsync(ct);
    await tx.CommitAsync(ct);
});
```

## Checklist before merging a data change

- [ ] Scoped context (or factory per unit), tenant supplied, no pooled tenant state in `OnConfiguring`
- [ ] Reads are `AsNoTracking` projections; lists bounded; no loop queries; split/single chosen deliberately
- [ ] Money/stock writes have a token; conflict path refreshes from database values and retries or conflicts
- [ ] Explicit transactions go through `CreateExecutionStrategy`; bulk writes check affected rows
- [ ] New store-owned entity has a query filter; null-tenant bypass not reachable from request paths
- [ ] Migration reviewed including snapshot; no new `PendingModelChangesWarning` suppression; index prefix starts with `StoreId` where store-scoped

## Sources

- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/dbcontext-configuration/index.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/advanced-performance-topics.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/tracking.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/efficient-querying.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/single-split-queries.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/concurrency.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/transactions.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/miscellaneous/connection-resiliency.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/execute-insert-update-delete.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/filters.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/managing-schemas/migrations/managing.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/logging-events-diagnostics/interceptors.md
