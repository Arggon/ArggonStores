# A3 EF Core and data access — dotnet/efcore, dotnet/EntityFramework.Docs, dotnet/SqlClient

Scope for ArggonStores: .NET 11 SDK (`global.json` pins 11.0.100), Microsoft.EntityFrameworkCore 11.0.1 and Npgsql.EntityFrameworkCore.PostgreSQL 11.0.0 (`Directory.Packages.props`), multi-tenant store isolation via tenant query filters in `PosDbContext`, and money/stock writes through sales, inventory, cash shifts and billing. Every numbered finding below carries the five evidence fields; a finding missing any field was deleted rather than inferred.

## Sources

- `dotnet/EntityFramework.Docs` — pinned SHA `9bd32d7604a5309d6747da6caec386b530e6cae2` (default branch `main`, verified with `gh api repos/dotnet/EntityFramework.Docs/commits/HEAD`). Sparse clone `--depth 1 --filter=blob:none --sparse` into `/tmp/opencode/dotnet-research/a3/EntityFramework.Docs`, sparse paths `entity-framework/core` and `samples/core` (18M on disk). `gh auth status` passed for account Arggon before cloning, so no curl fallback was needed.
- `dotnet/efcore` — pinned SHA `6f08c435cb00b2fd156c42862b274b4d82c1521a` (default branch `main`, verified with `gh api repos/dotnet/efcore/commits/HEAD`). Sparse clone `--depth 1 --filter=blob:none --sparse` into `/tmp/opencode/dotnet-research/a3/efcore`, sparse paths `src/EFCore`, `src/EFCore.Relational`, `src/Microsoft.Data.Sqlite.Core` (31M on disk). No full clone was made.
- `dotnet/SqlClient` — pinned SHA `aff6d4c7ba75f8d22b8956d1ce7094616cf708e4` (default branch `main`, verified with `gh api repos/dotnet/SqlClient/commits/HEAD`). Sparse clone `--depth 1 --filter=blob:none --sparse` into `/tmp/opencode/dotnet-research/a3/SqlClient`, sparse path `doc` (5M on disk). Its on-disk docs concern SQL Server and Windows impersonation pooling; see Conflicts and non-applicable for why no numbered finding is taken from it for this Postgres stack.

## Findings

### 1. DbContext lifetime is a single short unit-of-work

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/dbcontext-configuration/index.md
path: entity-framework/core/dbcontext-configuration/index.md
quote:
> The lifetime of a `DbContext` begins when the instance is created and ends when the instance is [disposed](/dotnet/standard/garbage-collection/unmanaged). A `DbContext` instance is designed to be used for a _single_ [unit-of-work](https://www.martinfowler.com/eaaCatalog/unitOfWork.html). This means that the lifetime of a `DbContext` instance is usually very short.
why: Sale and stock writes should live in one short request unit so a partial checkout cannot leave cash and stock inconsistent.
applies_to: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs; src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs

### 2. DbContext is not thread-safe and must be disposed

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/dbcontext-configuration/index.md
path: entity-framework/core/dbcontext-configuration/index.md
quote:
> - [DbContext is **Not thread-safe**](#avoiding-dbcontext-threading-issues). Don't share contexts between threads. Make sure to [await](/dotnet/csharp/language-reference/operators/await) all async calls before continuing to use the context instance.
why: Sharing one PosDbContext across threads would corrupt tracking for a sale or stock reservation in progress.
applies_to: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs; src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs

### 3. Scoped context per HTTP request is the web default

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/dbcontext-configuration/index.md
path: entity-framework/core/dbcontext-configuration/index.md
quote:
> In many web applications, each HTTP request corresponds to a single unit-of-work. This makes tying the context lifetime to that of the request a good default for web applications.
why: Each store API request should receive a fresh scoped context bound to the authenticated tenant for that request.
applies_to: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 4. Use a DbContext factory when DI scope does not match the unit-of-work

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/dbcontext-configuration/index.md
path: entity-framework/core/dbcontext-configuration/index.md
quote:
> Some application types (e.g. [ASP.NET Core Blazor](/aspnet/core/blazor/)) use dependency injection but do not create a service scope that aligns with the desired `DbContext` lifetime. Even where such an alignment does exist, the application may need to perform multiple units-of-work within this scope. For example, multiple units-of-work within a single HTTP request.
why: A long-lived Blazor circuit or a request needing several units of work must not reuse one scoped context for unrelated operations.
applies_to: src/blazor/ArggonStores.Web/; src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 5. CONFLICT: only pool DbContext when performance testing proves a boost

source: https://github.com/dotnet/efcore/blob/6f08c435cb00b2fd156c42862b274b4d82c1521a/src/EFCore/Extensions/EntityFrameworkServiceCollectionExtensions.cs
path: src/EFCore/Extensions/EntityFrameworkServiceCollectionExtensions.cs
quote:
>     ///         injected into the context will only be resolved once from the initial scope.
>     ///         Only consider using DbContext pooling when performance testing indicates it provides a real boost.
why: Pooling should be adopted for the POS API only after local measurement proves a real gain on this hardware and database.
applies_to: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 6. CONFLICT: pooled contexts cannot vary tenant state in OnConfiguring

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/advanced-performance-topics.md
path: entity-framework/core/performance/advanced-performance-topics.md
quote:
> Context pooling works by reusing the same context instance across requests; this means that it's effectively registered as a [Singleton](/aspnet/core/fundamentals/dependency-injection#service-lifetimes), and the same instance is reused across multiple requests (or DI scopes). This means that special care must be taken when the context involves any state that may change between requests. Crucially, the context's `OnConfiguring` is only invoked once - when the instance context is first created - and so cannot be used to set state which needs to vary (e.g. a tenant ID).
why: A pooled PosDbContext must not capture tenant identity in OnConfiguring because tenant identity changes per request and pooled instances outlive requests.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs; src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 7. Disposing a pooled factory context returns it to the pool

source: https://github.com/dotnet/efcore/blob/6f08c435cb00b2fd156c42862b274b4d82c1521a/src/EFCore/Infrastructure/PooledDbContextFactory.cs
path: src/EFCore/Infrastructure/PooledDbContextFactory.cs
quote:
> ///     A factory returning pooled <see cref="DbContext" /> instances. Disposing the instance returned by this factory returns
> ///     them to the internal pooling mechanism.
why: Code using a pooled factory must dispose every rented context so tenant scoped sale data does not leak into the next rental.
applies_to: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 8. Context pooling is orthogonal to driver connection pooling

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/advanced-performance-topics.md
path: entity-framework/core/performance/advanced-performance-topics.md
quote:
> Note that context pooling is orthogonal to database connection pooling, which is managed at a lower level in the database driver.
why: Npgsql connection pool tuning and EF context pooling are separate levers so database pool exhaustion on Postgres must be diagnosed in Npgsql settings.
applies_to: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 9. No-tracking queries fit read-only scenarios

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/tracking.md
path: entity-framework/core/querying/tracking.md
quote:
> No-tracking queries are useful when the results are used in a read-only scenario. They're generally quicker to execute because there's no need to set up the change tracking information. If the entities retrieved from the database don't need to be updated, then a no-tracking query should be used. An individual query can be set to be no-tracking. A no-tracking query also give results based on what's in the database disregarding any local changes or added entities.
why: Catalog and report reads that never save changes should avoid change tracking overhead on products and prices.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/MerchantDataExportRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/ProductRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/ReportsRepository.cs

### 10. No-tracking queries skip identity resolution

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/tracking.md
path: entity-framework/core/querying/tracking.md
quote:
> * Don't use the change tracker and don't do identity resolution.
> * Return a new instance of the entity even when the same entity is contained in the result multiple times.
why: Read models built from no-tracking sale or order queries cannot rely on duplicate rows sharing one object instance.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/SaleRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/MerchantDataExportRepository.cs

### 11. Tracking queries do not overwrite local values with database values

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/tracking.md
path: entity-framework/core/querying/tracking.md
quote:
> When the results are returned in a tracking query, EF Core checks if the entity is already in the context. If EF Core finds an existing entity, then the same instance is returned, which can potentially use less memory and be faster than a no-tracking query. EF Core doesn't overwrite current and original values of the entity's properties in the entry with the database values. If the entity isn't found in the context, EF Core creates a new entity instance and attaches it to the context. Query results don't contain any entity which is added to the context but not yet saved to the database.
why: Re-querying stock in the same context will not overwrite unsaved local values so stock checks after a failed save need a fresh context or explicit reload.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/StoreInventoryRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/CartRepository.cs

### 12. Project only the columns a query needs

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/efficient-querying.md
path: entity-framework/core/performance/efficient-querying.md
quote:
> This can be optimized by using `Select` to tell EF which columns to project out:
why: Storefront product lists should pull only displayed price and stock columns instead of whole tracked Product entities.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/StorefrontProductRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/DashboardRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/ReportsRepository.cs

### 13. Prefer a projection over Include when only few related fields are needed

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/efficient-querying.md
path: entity-framework/core/performance/efficient-querying.md
quote:
> Assuming we're going to need all of the blogs' posts, it makes sense to use eager loading here instead. We can use the [Include](xref:core/querying/related-data/eager#eager-loading) operator to perform the loading, but since we only need the Blogs' URLs (and we should only [load what's needed](xref:core/performance/efficient-querying#project-only-properties-you-need)). So we'll use a projection instead:
why: When only a few fields from related items are needed a projection beats Include because it avoids loading and tracking whole related entities.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/StorefrontProductRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/SaleRepository.cs

### 14. Split queries replace sibling JOINs with one query per collection

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/single-split-queries.md
path: entity-framework/core/querying/single-split-queries.md
quote:
> To work around the performance issues described above, EF allows you to specify that a given LINQ query should be *split* into multiple SQL queries. Instead of JOINs, split queries generate an additional SQL query for each included collection navigation:
why: Loading order items and payment transactions as two collections risks cartesian explosion so split queries belong on those multi-collection reads.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/CartRepository.cs

### 15. Split queries give no cross-query consistency guarantee

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/single-split-queries.md
path: entity-framework/core/querying/single-split-queries.md
quote:
> - While most databases guarantee data consistency for single queries, no such guarantees exist for multiple queries. If the database is updated concurrently when executing your queries, resulting data may not be consistent. You can mitigate it by wrapping the queries in a serializable or snapshot transaction, although doing so may create performance issues of its own. For more information, see your database's documentation.
why: A split order read racing a concurrent sale update can return items and payments from different points in time unless the read is transactionally consistent.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs

### 16. Lazy loading invites the N+1 problem

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/efficient-querying.md
path: entity-framework/core/performance/efficient-querying.md
quote:
> Because lazy loading makes it extremely easy to inadvertently trigger the N+1 problem, it is recommended to avoid it. Eager or explicit loading make it very clear in the source code when a database roundtrip occurs.
why: Iterating POS sale lines in a loop must not lazily trigger one query per product because checkout latency would grow with basket size.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/; src/api/ArggonStores.Infrastructure/Repositories/SaleRepository.cs

### 17. Compiled query delegates are thread-safe across contexts

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/advanced-performance-topics.md
path: entity-framework/core/performance/advanced-performance-topics.md
quote:
> Note that the delegate is thread-safe, and can be invoked concurrently on different context instances.
why: A compiled product lookup delegate can be shared across concurrent POS requests while each request still uses its own DbContext.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/ProductRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/StoreProductPriceRepository.cs

### 18. Compiled queries only accept simple scalar parameters

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/advanced-performance-topics.md
path: entity-framework/core/performance/advanced-performance-topics.md
quote:
> * When using parameters in compiled queries, use simple, scalar parameters. More complex parameter expressions - such as member/method accesses on instances - are not supported.
why: Compiled lookups for store products must pass simple store and barcode values rather than captured object members that EF cannot parameterize.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/ProductRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/StoreInventoryRepository.cs

### 19. CONFLICT: compiled models only when startup is measurably slow

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/advanced-performance-topics.md
path: entity-framework/core/performance/advanced-performance-topics.md
quote:
> Because of these limitations, you should only use compiled models if your EF Core startup time is too slow. Compiling small models is typically not worth it.
why: Building a compiled model for the large PosDbContext should wait until startup profiling shows model building is a material cost.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs; Directory.Packages.props

### 20. Concurrency tokens add a WHERE condition on save

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/concurrency.md
path: entity-framework/core/saving/concurrency.md
quote:
> Note that in addition to the `PersonId` in the WHERE clause, EF Core has added a condition for `Version` as well; this only modifies the row if the `Version` column hasn't changed since the moment we queried it.
why: Stock and cash updates should fail instead of overwriting when the xmin or row version moved since the row was read.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs; src/api/ArggonStores.Infrastructure/Repositories/StoreInventoryRepository.cs

### 21. Resolve concurrency conflicts from database values and retry

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/concurrency.md
path: entity-framework/core/saving/concurrency.md
quote:
> 1. Catch `DbUpdateConcurrencyException` during `SaveChanges`.
> 2. Use `DbUpdateConcurrencyException.Entries` to prepare a new set of changes for the affected entities.
> 3. Refresh the original values of the concurrency token to reflect the current values in the database.
why: A stock concurrency failure during checkout should be retried from refreshed database values instead of failing the whole sale blindly.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/StoreInventoryRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/CartRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs

### 22. One SaveChanges is atomic by default

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/transactions.md
path: entity-framework/core/saving/transactions.md
quote:
> By default, if the database provider supports transactions, all changes in a single call to `SaveChanges` are applied in a transaction. If any of the changes fail, then the transaction is rolled back and none of the changes are applied to the database. This means that `SaveChanges` is guaranteed to either completely succeed, or leave the database unmodified if an error occurs.
why: A sale and its stock movements saved in one SaveChanges must commit together or leave cash and stock unchanged.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs; src/api/ArggonStores.Infrastructure/Repositories/SaleRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/StockMovementRepository.cs

### 23. CONFLICT: manual transactions clash with implicit retry strategies

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/transactions.md
path: entity-framework/core/saving/transactions.md
quote:
> Manually controlling transactions in this way is incompatible with implicitly invoked retrying execution strategies. See [Connection Resiliency](xref:core/miscellaneous/connection-resiliency#execution-strategies-and-transactions) for more information.
why: A manual transaction around a sale must not be started outside the retry execution strategy when Npgsql retry on failure is enabled.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs; src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 24. CONFLICT: replay explicit transactions through the execution strategy delegate

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/miscellaneous/connection-resiliency.md
path: entity-framework/core/miscellaneous/connection-resiliency.md
quote:
> The solution is to manually invoke the execution strategy with a delegate representing everything that needs to be executed. If a transient failure occurs, the execution strategy will invoke the delegate again.
why: Sale and stock operations that need an explicit transaction should run inside the execution strategy delegate so transient failures replay the whole unit.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs; src/api/ArggonStores.Infrastructure/Repositories/WebhookEventRepository.cs

### 25. SaveChanges inside a transaction auto-creates a savepoint

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/transactions.md
path: entity-framework/core/saving/transactions.md
quote:
> When `SaveChanges` is invoked and a transaction is already in progress on the context, EF automatically creates a *savepoint* before saving any data. Savepoints are points within a database transaction which may later be rolled back to, if an error occurs or for any other reason. If `SaveChanges` encounters any error, it automatically rolls the transaction back to the savepoint, leaving the transaction in the same state as if it had never started. This allows you to possibly correct issues and retry saving, in particular when [optimistic concurrency](xref:core/saving/concurrency) issues occur.
why: A failed save inside a larger purge or sale transaction should roll back to the savepoint so valid earlier work in that transaction can be corrected and retried.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs; src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs

### 26. ExecuteDelete runs set-based without the change tracker

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/execute-insert-update-delete.md
path: entity-framework/core/saving/execute-insert-update-delete.md
quote:
> Aside from being simpler and shorter, this executes very efficiently in the database, without loading any data from the database or involving EF's change tracker. Note that you can use arbitrary LINQ operators to select which Blogs you'd like to delete - these are translated to SQL for execution at the database, just as if you were querying those Blogs out.
why: Purge and bulk status changes should execute as set based SQL instead of loading and tracking every affected row.
applies_to: src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/WebhookEventRepository.cs

### 27. ExecuteUpdate can compute the new value from the current column

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/execute-insert-update-delete.md
path: entity-framework/core/saving/execute-insert-update-delete.md
quote:
> The above examples updated the property to a new constant value. `ExecuteUpdate` also allows referencing the existing property value when calculating the new value; for example, to increase the rating of all matching Blogs by one, use the following:
why: Atomic stock increments should be computed by the database from the current column value so simultaneous POS sales cannot lose an update.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/StoreInventoryRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs; src/api/ArggonStores.Infrastructure/Billing/Receptor/ReceptorProfileRepository.cs

### 28. Reuse singleton interceptor instances

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/logging-events-diagnostics/interceptors.md
path: entity-framework/core/logging-events-diagnostics/interceptors.md
quote:
> Always reuse the same singleton interceptor instance for all `DbContext` instances. Do not create a new instance each time the context is configured.
why: A future audit interceptor for money movements must be a reused singleton or EF will rebuild internal providers and may confuse tenant state.
applies_to: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs; src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs

### 29. Tenant query filters ride on the context forces tenant supply

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/filters.md
path: entity-framework/core/querying/filters.md
quote:
> This forces anyone constructing a context to specify its associated tenant ID, and ensures that only `Blog` entities with that ID are returned from queries by default.
why: Every new store owned table must join the tenant query filter or its rows can leak across stores through a forgotten manual filter.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs; tests/ArggonStores.Api.Tests/Tenancy/TenantQueryFilterTests.cs

### 30. Required navigations can drop parents filtered by a query filter

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/querying/filters.md
path: entity-framework/core/querying/filters.md
quote:
> Required navigations in EF imply that the related entity is always present. Since inner joins may be used to fetch related entities, if a required related entity is filtered out by the query filter, the parent entity may get filtered out as well. This can result in unexpectedly retrieving fewer elements than expected.
why: Required navigations from tenant scoped children to parents can silently drop rows when the parent is filtered out for another store.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs; src/api/ArggonStores.Infrastructure/Repositories/CashShiftRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs

### 31. Migrations are snapshot-driven files tracked in source control

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/managing-schemas/migrations/index.md
path: entity-framework/core/managing-schemas/migrations/index.md
quote:
> * When a data model change is introduced, the developer uses EF Core tools to add a corresponding migration describing the updates necessary to keep the database schema in sync. EF Core compares the current model against a snapshot of the old model to determine the differences, and generates migration source files; the files can be tracked in your project's source control like any other source file.
why: Schema changes for prices and stock must exist as reviewed migrations in source control rather than manual edits on the production Postgres database.
applies_to: src/api/ArggonStores.Infrastructure/Migrations/; src/api/ArggonStores.Infrastructure/Data/PosDbContextFactory.cs

### 32. Review migrations because scaffolded renames can lose data

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/managing-schemas/migrations/managing.md
path: entity-framework/core/managing-schemas/migrations/managing.md
quote:
> EF Core is generally unable to know when the intention is to drop a column and create a new one (two separate changes), and when a column should be renamed. If the above migration is applied as-is, all your customer names will be lost. To rename a column, replace the above generated migration with the following:
why: Renaming a money or stock column needs a reviewed RenameColumn migration because the scaffolded drop and add would erase existing values.
applies_to: src/api/ArggonStores.Infrastructure/Migrations/

### 33. Choose bundles for automation and reviewed SQL scripts for gated deployment

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/managing-schemas/migrations/applying.md
path: entity-framework/core/managing-schemas/migrations/applying.md
quote:
> For automated deployment, use a [migration bundle](#bundles). A bundle is a deployment artifact that can be generated in CI and executed later without the .NET SDK, the EF Core tools, or the application's source code. Use a [SQL script](#sql-scripts) instead when the SQL must be reviewed, modified, archived, or handed to a DBA before it is applied.
why: Production Postgres migrations for billing and stock should use a reviewed SQL script or a generated bundle with a deployment identity separate from the runtime identity.
applies_to: src/api/ArggonStores.Infrastructure/Migrations/; aspire/ArggonStores.AppHost/

### 34. Null never passes through a value converter

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/modeling/value-conversions.md
path: entity-framework/core/modeling/value-conversions.md
quote:
> A `null` value will never be passed to a value converter. A null in a database column is always a null in the entity instance, and vice-versa. This makes the implementation of conversions easier and allows them to be shared amongst nullable and non-nullable properties. See [GitHub issue #13850](https://github.com/dotnet/efcore/issues/13850) for more information.
why: Nullable money value objects must treat database null as null without invoking the decimal converter.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs

### 35. Queries cannot reach inside value-converted properties

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/modeling/value-conversions.md
path: entity-framework/core/modeling/value-conversions.md
quote:
> * It isn't possible to query into value-converted properties, e.g. reference members on the value-converted .NET type in your LINQ queries. Please vote (👍) for [GitHub issue #10434](https://github.com/dotnet/efcore/issues/10434) if this is something you need - but considering using a [JSON column](xref:core/what-is-new/ef-core-7.0/whatsnew#json-columns) instead.
why: Filters on converted money values must compare the provider form because EF cannot translate member access inside a converted value object in the query.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs; src/api/ArggonStores.Infrastructure/Repositories/StoreProductPriceRepository.cs

### 36. Pre-convention configuration applies one converter to every matching property

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/modeling/bulk-configuration.md
path: entity-framework/core/modeling/bulk-configuration.md
quote:
> EF Core allows the mapping configuration to be specified once for a given CLR type; that configuration is then applied to all properties of that type in the model as they are discovered. This is called "pre-convention model configuration", since it configures aspects of the model before the model building conventions are allowed to run. Such configuration is applied by overriding <xref:Microsoft.EntityFrameworkCore.DbContext.ConfigureConventions*> on the type derived from <xref:Microsoft.EntityFrameworkCore.DbContext>.
why: Money value objects used across many entities should get one pre-convention converter configuration so a new total column cannot silently miss its conversion.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs; src/api/ArggonStores.Domain/ValueObjects/

### 37. Composite index column order decides which prefixes are usable

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/efficient-querying.md
path: entity-framework/core/performance/efficient-querying.md
quote:
> Composite indexes can speed up queries which filter on multiple columns, but they can also speed up queries which don't filter on all the index's columns - depending on ordering. For example, an index on columns A and B speeds up queries filtering by A and B as well as queries filtering only by A, but it does not speed up queries only filtering over B.
why: Store scoped indexes should place StoreId first when queries also filter by product or sale so the index can serve the store prefix alone.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs

### 38. Filtered indexes index only a subset of rows

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/modeling/indexes.md
path: entity-framework/core/modeling/indexes.md
quote:
> Some relational databases allow you to specify a filtered or partial index. This allows you to index only a subset of a column's values, reducing the index's size and improving both performance and disk space usage. For more information on SQL Server filtered indexes, [see the documentation](/sql/relational-databases/indexes/create-filtered-indexes).
why: Partial unique indexes should guard nullable store scoped keys such as email so null rows do not block each other within a store.
applies_to: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs

### 39. Retry strategies buffer results internally on top of LINQ buffering

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/efficient-querying.md
path: entity-framework/core/performance/efficient-querying.md
quote:
> Note that this internal buffering occurs in addition to any buffering you cause via LINQ operators. For example, if you use <xref:System.Linq.Enumerable.ToList*> on a query and a retrying execution strategy is in place, the resultset is loaded into memory *twice*: once internally by EF, and once by <xref:System.Linq.Enumerable.ToList*>.
why: Large merchant exports under retry on failure can consume double memory so export streaming and batching must be measured on real tenant data.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/MerchantDataExportRepository.cs; src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs

### 40. Blazor WebAssembly must not be the EF tools startup project

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/cli/dotnet.md
path: entity-framework/core/cli/dotnet.md
quote:
> The CLI tools must execute application code using a .NET runtime. Don't use a platform-specific application, such as .NET MAUI, WinUI, Blazor WebAssembly, or Azure Functions, as the startup project for the tools. Instead, put migrations in a normal cross-platform .NET project with an [`IDesignTimeDbContextFactory<TContext>`](xref:core/cli/dbcontext-creation#from-a-design-time-factory), and use that project as both the target and startup project. See [Using a Separate Migrations Project](xref:core/managing-schemas/migrations/projects#platform-specific-applications).
why: The Blazor WASM project must never host EF tools because its migrations belong to the cross-platform Infrastructure design time factory.
applies_to: src/blazor/ArggonStores.Web/ArggonStores.Web.csproj; src/api/ArggonStores.Infrastructure/Data/PosDbContextFactory.cs

### 41. The Blazor Server factory lifetime problem does not occur in WebAssembly

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/miscellaneous/multitenancy.md
path: entity-framework/core/miscellaneous/multitenancy.md
quote:
> This issue doesn't occur in Blazor WebAssembly apps because the singleton is scoped to the user. Blazor Server apps, on the other hand, present a unique challenge. Although the app is a web app, it is "kept alive" by real-time communication using SignalR. A session is created per user and lasts beyond the initial request. A new factory should be provided per user to allow new settings. The lifetime for this special factory is scoped and a new instance is created per user session.
why: The current WASM client cannot use a server DbContext factory pattern for tenancy because it reaches data only through the authenticated API.
applies_to: src/blazor/ArggonStores.Web/; src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs

### 42. Dynamic queries cannot be precompiled

source: https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/performance/nativeaot-and-precompiled-queries.md
path: entity-framework/core/performance/nativeaot-and-precompiled-queries.md
quote:
> The above query is split across several statements, and dynamically composes the `Where` operator based on an external parameter; such queries cannot be precompiled. However, it is sometimes possible to rewrite such dynamic queries as multiple non-dynamic queries:
why: Optional filter search pages cannot be precompiled in their dynamic form so report and marketplace queries need static shapes or no precompilation claim.
applies_to: src/api/ArggonStores.Infrastructure/Repositories/MarketplaceSearchRepository.cs; src/api/ArggonStores.Infrastructure/Repositories/ReportsRepository.cs

## Conflicts and non-applicable

- CONFLICT pooling: Finding 5 (efcore source) and Finding 7 say pooling can help only when measured and that disposal returns contexts to the pool, while Finding 6 warns that pooled reuse makes `OnConfiguring` run once and forbids per-request tenant state there. Both stand as written in the pinned sources. Resolution recorded for ArggonStores, not taken from upstream: keep plain `AddDbContext` (as in `ServiceCollectionExtensions.cs` today) until a tenant-safe pooled factory that injects `ITenantContext` per rental is measured; do not pool naively.
- CONFLICT compiled queries: Finding 17 and Finding 18 permit sharing compiled delegates with scalar parameters, while Finding 19 limits compiled models to measurably slow startup and Finding 42 excludes dynamically composed queries from precompilation. Both stand. Report and marketplace search code that composes optional filters falls under Finding 42, not Finding 17.
- CONFLICT transactions and retry: Finding 23 states manual transactions are incompatible with implicitly invoked retrying execution strategies, and Finding 24 gives the delegate-based replay as the solution. Both stand and are already reconciled in this repo: `UnitOfWork.ExecuteInTransactionAsync` and `WebhookEventRepository` wrap `BeginTransactionAsync` in `Database.CreateExecutionStrategy()`, while `ServiceCollectionExtensions.cs` enables Npgsql retry on failure. New manual transactions must follow that wrapper or they will throw.
- CONFLICT split versus single queries: Finding 14 recommends split queries to avoid cartesian explosion, while Finding 15 warns split reads have no consistency guarantee across the separate queries. Both stand. `OrderRepository.cs` already mixes `AsSplitQuery()` and `AsSingleQuery()`; each multi-collection read needs its own consistency decision rather than a global default.
- Non-applicable — `dotnet/SqlClient` (pinned `aff6d4c7ba75f8d22b8956d1ce7094616cf708e4`): the sparse-checked docs under `doc/` cover SQL Server connection pooling by Windows identity and logon session. ArggonStores runs Npgsql against Postgres on Linux containers, has no Windows integrated security, and sets pooling through the Npgsql connection string in `ServiceCollectionExtensions.cs`. No numbered finding was taken from SqlClient; Finding 8 covers the driver-level pooling distinction from the EF docs instead.
- Non-applicable in part — SQL Server specifics inside otherwise applicable docs: Finding 25 savepoints quotes the general savepoint mechanism, and the adjacent SQL Server MARS incompatibility warning in the same upstream page does not apply to the Npgsql/Postgres provider used here. Finding 38 likewise takes only the filtered-index mechanism; the SQL Server example link in the quote is not a recommendation to use SQL Server syntax. Finding 20 uses the upstream `Version` example; ArggonStores maps the same idea to Postgres `xmin` (`Property<uint>("xmin").IsRowVersion()`) and to `StoreInventory.RowVersion`, both configured in `PosDbContext.cs`.
- Non-applicable — Blazor Server patterns for the current client: Finding 4 and the second half of Finding 41 describe Blazor Server circuits and scoped factories. `src/blazor/ArggonStores.Web` is a WebAssembly client whose services call the API over `HttpClient` (`ApiClient.cs`, `CustomerHttpService.cs`) and references no EF Core or Npgsql package in its project file, so no browser-side `DbContext` exists to pool, scope or factory-create. Findings 40 and 41 are the applicable WASM guidance.
- Non-applicable — EF6 documentation set, Cosmos DB and InMemory providers, and NativeAOT publishing: none are used by this repo (`Directory.Packages.props` carries EF Core 11.0.1 plus the Npgsql provider only, and the API publishes as a normal server app via Aspire). Finding 42 is retained only as the precompilation limit for dynamic queries; the experimental NativeAOT interceptor generation around it is not adopted.

## Validation log

- Measured in repo root: `rg -c "^source:" docs/research/dotnet-org/a3-efcore-data.md; echo exit:$?` printed `42` then `exit:0`.
- Measured: `wc -l docs/research/dotnet-org/a3-efcore-data.md` printed `413 docs/research/dotnet-org/a3-efcore-data.md`.
- Measured: `git status --porcelain` printed only `?? docs/research/` (this file is the sole new path).
- Quote check: a Python script in `/tmp` parsed all 42 findings, confirmed every field present, every quote at most 3 lines, and every quote found verbatim (whitespace-normalised) in its pinned-SHA file under `/tmp/opencode/dotnet-research/a3/`; result `findings=42`, `BAD: none`.
- Local-claims check: targeted `rg` over `src` confirmed `AddDbContext<PosDbContext>` with `UseNpgsql` plus `EnableRetryOnFailure`, `CreateExecutionStrategy` in `UnitOfWork.cs` and `WebhookEventRepository.cs`, tenant `HasQueryFilter` in `PosDbContext.cs`, `AsSplitQuery` and `AsSingleQuery` in `OrderRepository.cs`, and no `AddInterceptors`, `ConfigureConventions`, lazy-loading proxies, `CompileQuery` or `IgnoreQueryFilters` in `src`.
