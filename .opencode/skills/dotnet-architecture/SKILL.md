---
name: dotnet-architecture
description: "Guides layer placement, dependency direction, DTO ownership, store isolation, money/stock invariant ownership, and DI or hosted-service placement in ArggonStores. Use when the user says \"where should this code live\", \"which project owns this\", \"add a new service\", \"new DTO\", or \"where do hosted services go\", and when a change crosses Domain, Application, Infrastructure, Api, Shared, or Blazor boundaries."
---

# .NET architecture — ArggonStores

Place every new type in the layer that owns its invariant. When in doubt, the dependency arrow decides: inner layers never name outer-layer types.

## Decision table

| When A | Do B | Never C | Verify D |
|---|---|---|---|
| Adding a business rule or invariant | Put it on the Domain entity or in the owning Application service | Put it in a controller, Blazor component, or repository query | Test hits the rule directly |
| Adding persistence access | Abstraction in Application/Domain, implementation in Infrastructure | Leak EF Core types into Application signatures | EF grep in Application shrinks (see below) |
| Adding a request/response type | Record DTO in `src/shared/ArggonStores.Shared/<Feature>/` | Wire DTOs in Web `Models/`, Web services, Application, or controllers | No new wire DTO outside Shared |
| Cross-layer or money/versioning decision | ADR in `docs/adr/` first or with the code | Let the boundary drift silently | ADR + `ARCHITECTURE.md` agree with diff |
| Touching a file over ~800 lines | Extract by feature/responsibility before adding logic | Grow `OrderService`/`PosDbContext`-scale files | `wc -l` on touched files flat or down |
| Adding background work | Host it from Api (see Hosted services) | Hide a hosted service inside a feature service | Registration visible in `Program.cs` |

## Verified layer map

Dependency direction is inward only (verified project references):

- `src/api/ArggonStores.Domain/` — leaf, no project references. Pure entities, value rules (`Money.cs`), tenancy contracts (`Tenancy/ITenantContext.cs`).
- `src/shared/ArggonStores.Shared/` — leaf, no project references. Canonical wire DTOs and formatting helpers (`Formatting/MoneyMath.cs`, `Formatting/MoneyFormat.cs`) shared by Api and Blazor.
- `src/api/ArggonStores.Application/` — references Domain and Shared only. Feature-folder services (`Orders/`, `Sales/`, `Stores/`, `Billing/`, `Cart/`, `Categories/`, `Auth/`, `Products/`).
- `src/api/ArggonStores.Infrastructure/` — references Application and Domain. EF Core `PosDbContext`, repositories, UnitOfWork, external clients, tenancy implementation.
- `src/api/ArggonStores.Api/` — composition root. References Application, Infrastructure, ServiceDefaults. Controllers, filters, middleware, hubs, hosted services, `Program.cs` DI wiring.
- `src/blazor/ArggonStores.Web/` — references only Shared among product projects. UI state and `HttpClient` calls only; never a DbContext.

Design from consumer scenarios (POS, backoffice, storefront, marketplace), not repository shapes. Public types are nouns in PascalCase; methods/events are verb phrases; public names carry no underscores or separators.

## Where new code goes

1. Domain entity/invariant → `ArggonStores.Domain/Entities/`; tenancy contracts stay in `Domain/Tenancy/`.
2. Use-case orchestration, intent validation, transaction-boundary choice → `ArggonStores.Application/<Feature>/`.
3. EF mappings, repositories, raw SQL, payment/mail/provider clients, `PosDbContext` → `ArggonStores.Infrastructure/`.
4. HTTP shape, auth/store filters, SignalR hub, hosted-service lifetime, startup wiring → `ArggonStores.Api/`.
5. Wire DTO consumed by Api and Web → `ArggonStores.Shared/<Feature>/` as a `sealed record` (value equality); annotate nullability on every new public member, including `Try*` out-parameters (`[MaybeNullWhen(false)]` generic, `[NotNullWhen(true)]` non-generic).
6. Blazor-only view state → `src/blazor/ArggonStores.Web/`; display totals there are never authoritative (see Money/stock).
7. Introduces or materially alters a cross-project contract (shared DTO shape/home, layer responsibility, composition-root wiring in `Api/Program.cs`) → in the same change add an ADR in `docs/adr/` with the next sequential number (currently `0020-<slug>.md`, after `0019`): `# ADR-0020: <title>`, `- **Status:** Accepted`, then `## Context`, `## Decision`, `## Consequences`. An `ARCHITECTURE.md` mention alone does not record it.

Slice by feature folder inside each layer; do not create a new top-level folder per file type. A feature change lands as one folder per layer plus one Shared DTO folder, readable together.

## Anti-pattern: EF types in Application (current violation)

`ArggonStores.Application.csproj:10` takes the EF Core package directly, `Common/IDbExceptionInspector.cs:1,7` exposes `DbUpdateException`, 13 Application files import EF Core, and services catch EF exception types directly (e.g. `Sales/SaleService.cs:267`). Do not add a 14th site; new code keeps Application persistence-agnostic and Infrastructure translates.

Before (illustrative, modelled on `IDbExceptionInspector.cs`):

```csharp
using Microsoft.EntityFrameworkCore;
public interface IDbExceptionInspector
{
    bool IsUniqueViolation(DbUpdateException exception);
}
```

After (illustrative): Application owns the outcome type; Infrastructure adapts EF exceptions into it.

```csharp
public sealed record DbSaveOutcome(string? SqlState, bool IsUniqueViolation, bool IsForeignKeyViolation);
public interface IDbExceptionInspector
{
    DbSaveOutcome Inspect(Exception exception);
}
```

DTOs outside Shared is the second current violation: `src/blazor/ArggonStores.Web/Models/Common.cs:101` (`StockVersionResponse`), `Application/Cart/EcommerceCartDto.cs:4`, `Application/Auth/RefreshRequest.cs:5`. New DTOs belong in Shared; migrating existing ones is separate cleanup work.

## Store isolation — enforcement points

Every store-scoped path re-checks ownership on the server; Blazor route guards are UX only. All of these must hold for new code:

1. HTTP scope: `Api/Middleware/TenantContextMiddleware.cs` sets `RunAs` from the JWT store claim or storefront subdomain.
2. Endpoint gate: class-level `[RequireStore]` on staff controllers (`Filters/RequireStoreAttribute.cs`); per-action `[RequireStore(ParameterName = "id")]` where the route carries the id. Known gap: `CashController.cs:13` and `CategoriesController.cs:12` lack class-level `[RequireStore]` — do not copy that shape.
3. Query filter: `Infrastructure/Data/PosDbContext.cs:1524` filters every `ITenantScoped` entity by `StoreId`; never add `IgnoreQueryFilters`. Note `:115` bypasses the filter when tenant is null — construction without `ITenantContext` is a defect to surface, not a supported mode.
4. Background/real-time: webhook processing opens `RunAs(eventStoreId)` (`Api/Services/WebhookEventProcessingService.cs:114`); `Hubs/OrdersHub.cs:35` derives store from the connection user. Hosted work opens an explicit store/platform scope, never ambient state.

## Money and stock invariants

- Rounding/money rules live in Domain (`Money.Round`, used by `Domain/Entities/SaleItem.cs:89`) and Shared helpers (`MoneyMath`/`MoneyFormat`); new money math goes there, not in a page or controller.
- Stock deduction and cash-shift effects are owned by the Application service running the transaction (`Sales/SaleService.cs`) and executed atomically in Infrastructure (e.g. `TryDeductStockAtomicallyAsync`). Endpoints, repositories, and clients never mutate money/stock directly.
- Blazor cart/subtotal/tax display is provisional; the server recomputes from stored prices on every write.
- Concurrency tokens (`xmin`/`IsRowVersion`) guard stock/cash rows; a conflict surfaces one uniform retry-or-conflict outcome from Application, never raw EF exceptions to controllers.
- Cross-field options that move money (payment, tax, retention) get an `IValidateOptions` validator with validate-on-start; inert display options may bind plainly. Domain events dispatch before `SaveChanges` in the same unit of work; outbox/integration events publish after commit with per-entry state — pick one timing per event, never mix.

## DI registration surface

- Infrastructure registers behind one call: `builder.Services.AddInfrastructure(...)` (`Api/Program.cs:360`) → `Infrastructure/Extensions/ServiceCollectionExtensions.cs` (DbContext, tenancy, repositories, UnitOfWork, security, email).
- Application services register individually in `Api/Program.cs` (no `AddApplication` extension exists): `AddScoped<IOrderService, OrderService>()` etc. Register new services there, scoped, beside feature siblings.
- Domain and Shared register nothing; Web registers clients/state in `src/blazor/ArggonStores.Web/Program.cs` only.

## Hosted services placement

Implementations live in `src/api/ArggonStores.Api/Services/` and register in `Api/Program.cs`, mostly inside the `Jobs:Enabled` block (default true); startup validators/checks register unconditionally (`Program.cs:171,318,460`). The one precedent outside Api is `EmailProviderOffWarningService`, registered from Infrastructure's email extension — use that shape only for a purely infrastructure-owned warning, and say so. New recurring work: Api/Services implementation, `Program.cs` registration under the jobs gate, explicit tenant/platform scope, cancellation token honored. Join the exhaustive guard lists in the same change: a new `RunAsPlatform(` caller adds its path to `tests/ArggonStores.Api.Tests/Build/RunAsPlatformAllowlistTests.cs`, and a new Jobs-gated worker adds its type to `Workers` in `JobsEnabledHostedServiceTests.cs` — both guards enumerate every site/worker and fail otherwise.

## Hotspot and ADR triggers

- Hotspot trigger: a non-generated file over ~800 lines, or ~25+ methods, is refactor-first. Measured today: `Application/Orders/OrderService.cs` 1658 lines, `Infrastructure/Data/PosDbContext.cs` 1527, `Infrastructure/Billing/PlatformMercadoPagoClient.cs` 1083, `Api/Program.cs` 894 (B2 hotspot table). Extract a feature/responsibility slice, keep observable behavior identical, prove with build + existing tests.
- ADR trigger: any change to layering, DTO home, tenancy enforcement, money/stock ownership, deployment mode, or API versioning needs an ADR in `docs/adr/` (next number after 0019) before or with the code, plus an `ARCHITECTURE.md` update if the map above changes. ADRs 0010/0011/0012/0014 are referenced by 0017/0018 but absent — cite them as missing, never as present.

## Sources

- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Domain/Ordering.Domain.csproj
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Ordering.API.csproj
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Extensions/Extensions.cs
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Infrastructure/OrderingContext.cs
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Application/Behaviors/TransactionBehavior.cs
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Infrastructure/Idempotency/RequestManager.cs
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-data/skills/optimizing-ef-core-queries/SKILL.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet/skills/csharp-refactoring/SKILL.md
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/api-guidelines/nullability.md
- https://github.com/dotnet/csharplang/blob/e7795d303c407a73ff54b955fbd80ef30b7174c4/proposals/csharp-9.0/records.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/CONTRIBUTING.md
