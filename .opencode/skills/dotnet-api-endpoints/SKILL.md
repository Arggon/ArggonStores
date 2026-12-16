---
name: dotnet-api-endpoints
description: "Guides adding or changing ArggonStores ASP.NET Core controller endpoints: routing, validation, ProblemDetails errors, authorization, store scope, rate limiting, pagination, OpenAPI, and idempotency. Use when the user says \"add a new endpoint\", \"new API route\", \"fix the error shape\", \"ProblemDetails\", or \"rate limit this action\", and when the work touches src/api/ArggonStores.Api controllers or Program.cs."
---

# .NET API endpoints — ArggonStores

Today the API is controllers only, unversioned, with a custom error shape. New endpoints follow today's conventions; direction-of-travel items are product decisions to flag, not liberties to take inside a feature PR.

## Decision table

| When A | Do B | Never C | Verify D |
|---|---|---|---|
| Adding an endpoint | Controller action in `Controllers/<Feature>Controller.cs`, Application service call only | EF/`DbContext`, money math, or totals logic in the action | Api.Tests exercise the route |
| Endpoint is store-scoped | `[RequireStore]` on the new controller (class) or new action; per-action `ParameterName` when route carries id | Rely on TenantContext middleware, store-scope policy, or `GetRequiredStoreId()` alone — none is the gate attribute | Added lines contain `[RequireStore]`; cross-store id rejected |
| Mutating authenticated action | `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` on the action | Omit the attribute and assume a global limiter | Added lines contain `EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)` |
| Building a coded `ProblemDetails` | `<Feature>ErrorCodes.CodeKey` + distinct `<Feature>ErrorCodes.<Value>` constants from Shared | Literal `"code"` key or literal code values at the call site | Call site references only shared constants |
| Action lacks auth metadata | Authenticated by policy, or explicit `[AllowAnonymous]` for a public read only | Ship a metadata-less action | Unauthenticated request gets 401 |
| Input can be invalid | Boundary + Application-service validation into central error shape | Trust Blazor checks or nullability alone | Invalid payload test returns 400 |
| List endpoint | `Pagination.Normalize` + `PaginatedResponse<T>` from Shared | Unbounded `List<T>` | `pageSize=0`→20, `>100`→100 |
| Non-idempotent POST (sale/payment/checkout) | Persist idempotency record before effects | Create a second sale on retry | Duplicate submit creates one record |
| Breaking route/payload change | Flag versioning product decision | Silently break contract or invent version segment | Decision recorded; old clients pass |

## Conventions as-is today

Registration is `app.MapControllers()` (`ArggonStores.Api/Program.cs:814`); no Minimal API surface exists, so do not add `MapGroup` endpoints ad hoc. A future Minimal API slice uses `TypedResults` over `Results`, nested `MapGroup`, `AddValidation` before handlers, and DI captured inside `IEndpointFilter` implementations (filters run FIFO before `next`, FILO after).

Controllers: 26 files, each `[ApiController]` + literal `[Route("api/<feature>")]` (e.g. `api/products`, `api/stores`, `api/cash`), constructor-injected Application services, actions returning `ActionResult<T>`/`IActionResult`. Verbs today are mostly GET/POST with some PUT/DELETE and zero PATCH — prefer PUT for full replacement like neighbouring actions. Route naming is lowercase plural feature nouns with nested `{storeId:guid}` segments (`StoresController.cs:404` pattern); no verb-in-path inventions. DTOs are Shared `sealed record`s named with nouns; annotate possibly-null returns nullable and keep runtime argument validation even on non-nullable parameters at HTTP boundaries. Every Blazor-facing endpoint re-checks authorization on the server; client guards are UX only.

## Validation — truth today

There is **no FluentValidation** in the repo (zero `AbstractValidator`/`FluentValidation` matches). Validation is manual and layered: sparse DataAnnotations on a few Shared/Application DTOs, hand validators such as `Shared/Products/ProductValidator.cs:23` called from services (`ProductService.cs:536`), and service-layer `Error.Validation`/`DomainValidationException` results (167 matches in Application). There is no `InvalidModelStateResponseFactory`, so model-state failures are not centrally reshaped today. New endpoints keep that shape: boundary checks in the action for shape, domain checks in the Application service for invariants, both funnelled into the central error mapper. Adopting FluentValidation or `AddValidation()` is a separate registration decision, never a per-endpoint drive-by; if adopted for a Minimal API slice, share one validation model with Blazor forms. New endpoints also carry `[ProducesResponseType]` — today only 7 of 26 controller files do (`SalesController.cs:90` action is undocumented).

## Errors — ProblemDetails direction vs current truth

Current truth: the 500 handler in `Program.cs:748` writes custom `{ error, statusCode, traceId }` JSON and always sets 500 (`:737`); `Extensions/ErrorHttpMapper.cs:25` builds `ProblemDetails` only for the coded-400 case and returns plain `Conflict()`/`NotFound()`/`BadRequest(message)` otherwise (`:52-54`); several controllers carry private `Problem(...)` helpers (`BillingController.cs:218`, `BillingReceptorController.cs:107`, `PlatformAdminController.cs:215`). Direction: one central RFC 9457 `ProblemDetails` mapper (`AddProblemDetails` semantics) for every error shape, including validation errors and rate-limit rejections. Until that lands, route new errors through `ErrorHttpMapper`, never invent a fourth shape, and treat migrating the 500 handler as its own change.

### Error codes — shared constants are mandatory for every coded error

Define every `ProblemDetails` code key and code value as `public const string` in a `public static class <Feature>ErrorCodes` in `ArggonStores.Shared`, in the feature folder/namespace, in a file named `<Feature>ErrorCodes.cs` — the existing shape is `CartErrorCodes.cs:3-5` (`CodeKey = "code"` plus value constants) and `CategoryErrorCodes.cs:3-5`. The literal `"code"` lives only inside that Shared class as its `CodeKey` member. If no `<Feature>ErrorCodes` class exists for your feature yet, create it in Shared in the same change (for products: `src/shared/ArggonStores.Shared/Products/ProductErrorCodes.cs`, namespace `ArggonStores.Shared.Products`, with `CodeKey`, `ConcurrencyConflict` and `DuplicateBarcode`); creating that constants class is not a new helper method, and building the `ProblemDetails` at the call site never excuses inline literals.

At every call site reference only the constants, with exactly this assignment shape: `problem.Extensions[<Feature>ErrorCodes.CodeKey] = <Feature>ErrorCodes.<DistinctValue>;`. Never write `Extensions["code"]`, never write a literal code value such as `"product-concurrency-conflict"` in a controller, and never reuse one constant for two distinct causes the client must tell apart — distinct causes get distinct constants. Copying the literal-key sites (`AuthController.cs:60`, `BillingController.cs:224`) is copying a known inconsistency, not a convention.

When an Application-service save can fail with an EF persistence conflict, catch `DbUpdateConcurrencyException` first and `DbUpdateException` second (or one `DbUpdateException` catch branching on `is DbUpdateConcurrencyException`); in each catch `LogWarning`, build a 409 `ProblemDetails` (`Status = StatusCodes.Status409Conflict`, `Type = "about:blank"`, human `Detail` telling the user to reload and retry) at that call site, set the extension with the matching distinct constant above, and `return Conflict(problem);`. Never return raw `Conflict(ex.Message)`, never fall back to a bare 500 in that catch, and never route the 409 through `ErrorHttpMapper` — it returns plain `Conflict(message)` for 409 (`ErrorHttpMapper.cs:52`) and drops the code extension. Do not edit `ErrorHttpMapper.cs` to work around this; the coded 409 is built at the call site from the Shared constants.

Before (current shape, modelled on `Program.cs:748`):

```csharp
var json = JsonSerializer.Serialize(new { error = "Internal Server Error", statusCode = 500 });
```

After (direction, illustrative): one central construction site.

```csharp
var problem = new ProblemDetails { Status = 500, Title = "Internal Server Error", Type = "about:blank" };
return controller.Problem(problem.Title, problem.Detail, problem.Status.Value);
```

## Auth, store scope, rate limiting

`DefaultPolicy` requires an authenticated JWT bearer user (`Program.cs:453`); named policies cover staff store scope (`StaffAuthDefaults.StoreScopePolicy`), customer, Manager role (`BillingController.cs:16`), and PlatformAdmin step-up (`PlatformAdminController.cs:17-18`). There is **no `FallbackPolicy`** (zero matches): a new metadata-less endpoint is reachable until proven otherwise. The secure-by-default direction is a fallback policy requiring authentication with explicit anonymous only for public reads, gated on auditing the 34 `[AllowAnonymous]` sites — flag it, do not quietly rely on defaults.

`[RequireStore]` is mandatory on every store-scoped surface you add or touch. On a new store-scoped controller put it class-level (`ProductsController.cs:16`, `SalesController.cs:22`, `BillingController.cs:17`, `StoresController.cs:30`, with per-action `ParameterName = "id"` and `UniformNotFound` variants). On a new action in an existing controller that has no class-level `[RequireStore]`, put `[RequireStore]` directly on the new action (`RequireStoreAttribute.cs:9-10` allows Method; method-level uses at `FederationController.cs:87`, `StoresController.cs:99`) or add the class-level attribute to that controller in the same change — at least one of those lines must be in your added lines. Known gaps are not templates: `CashController.cs:13` and `CategoriesController.cs:12` lack class-level `[RequireStore]` (Categories carries the store-scope policy instead); never copy that omission, and never treat the store-scope policy, TenantContext middleware, or a `User.GetRequiredStoreId()`/`GetStoreId()` call in the body as a substitute for the attribute — keep the body call (store from tenant context, never from body/query) and add the attribute too.

Rate limiting is attribute-driven and mandatory: there is **no `GlobalLimiter`**, so an action without `[EnableRateLimiting(...)]` is unthrottled. Put `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` on every new mutating authenticated staff action — `AuthenticatedApi` is the verified policy constant (`RateLimitPolicies.cs:14` = `"AuthenticatedApiPolicy"`, registered at `RateLimiterPolicyExtensions.cs:57`, used e.g. at `BillingController.cs:113`, `AccountController.cs:133`); do not invent a policy name or write the raw string when the constant exists. Select the named policy by surface instead for other kinds — `PublicRead` for public reads, `Cart`/`Order` for storefront cart/order, `Webhook` for webhooks, `Login` for login — wired by `AddAppRateLimiting()` (`Program.cs:155`) + `UseRateLimiter()` (`:762`); `AnonymousRouteRateLimitCheck` fails startup if an anonymous route has no limiter (exemption list empty, `AnonymousRouteRateLimitCheck.cs:11`). Rejections currently write custom JSON (`RateLimiterPolicyExtensions.cs:135`); direction is the central ProblemDetails shape. Fixed-window policies with bounded queues are the reference shape for login/webhook/storefront limits.

Before finishing a new endpoint, run this self-check on your own diff and fix it before reporting done: added lines contain `[RequireStore]` for any store-scoped action; added lines contain `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` for any mutating authenticated staff action; no controller line contains `Extensions["code"]` or a literal code value; the new action contains no `DbContext`/`SaveChanges`, no `BadRequest(ex.Message)`, and no catch-all bare `StatusCode(StatusCodes.Status500InternalServerError)` copied from a sibling — route known validation failures through the central mapper inside the action, `return this.ToActionResult(...)` with the service `Error` (the `CashController.cs:63` shape), carrying `<Feature>ErrorCodes.CodeKey` in its metadata. Omitting the generic catch is correct; let unexpected failures propagate instead of inventing a fifth error shape.

## Pagination

Central helper `Application/Common/Pagination.cs`: `DefaultPageSize = 20`, `MaxPageSize = 100`, `MaxPage = 10_000`; `ClampSize` maps `<=0` to 20 and clamps to `[1,100]`, `ToSkip` uses normalized values. Controller defaults vary today (Products 20 at `ProductsController.cs:42`, Storefront 24 at `StorefrontController.cs:79`) and some lists are still unpaged (`PublicController.GetAll`, `CategoriesController.GetCategories`). New lists use `Pagination.Normalize`/`ToSkip`, pair a count query with skip/take, and return `PaginatedResponse<T>` (`Shared/Products/Product.cs:56`); never expose an unbounded list.

## OpenAPI — conflict to respect

Today Swashbuckle: `AddSwaggerGen` (`Program.cs:202`) plus `UseSwagger`/`UseSwaggerUI` in Development. The built-in direction is `AddOpenApi` (named documents, e.g. separate internal/public) + Development-only `MapOpenApi`, OpenAPI 3.2 by default on .NET 11 unless pinned. That swap is a blocked product decision: in feature work keep Swashbuckle compiling, add `[ProducesResponseType]` to new actions, and do not register a second documentation system.

## Idempotency

There is no `Idempotency-Key` header today (zero matches in Api). Sale creation dedupes by `ExternalId` (`SaleService.cs:69` → returns existing sale; `SalesController.cs:69`), webhooks dedupe before insert, and billing domains carry `IdempotencyKey` (61 matches). Direction: payment/checkout/webhook commands persist a request record keyed by a client-supplied id **before** applying effects (eShop `RequestManager` pattern), so retries/redeliveries cannot double-charge. New money-moving POSTs state their idempotency key source in the action; until the header exists, reuse the domain-key pattern and say so in the PR.

Before (illustrative, action without store gate, limiter, or paging):

```csharp
[HttpGet]
public async Task<IActionResult> GetCategories() => Ok(await _service.GetAllAsync());
```

After (illustrative, following today's controller conventions):

```csharp
[RequireStore]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
[ProducesResponseType(typeof(PaginatedResponse<CategoryListDto>), StatusCodes.Status200OK)]
[HttpGet]
public async Task<ActionResult<PaginatedResponse<CategoryListDto>>> GetCategories([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
{
    var (normalizedPage, normalizedSize) = Pagination.Normalize(page, pageSize);
    return Ok(await _service.GetPageAsync(normalizedPage, normalizedSize, ct));
}
```

## Versioning — product decision, flagged

Routes are unversioned (`[Route("api/stores")]`, `StoresController.cs:28`; `[Route("api/products")]`, `ProductsController.cs:14`); `AddApiVersioning`/`ApiVersion` have zero matches and `[HttpPatch]` is unused. Do not invent `/v1/` segments in a feature PR. When a contract change would break a client, stop and record the decision; the reference shape when adopted is `ReportApiVersions = true` on every response plus shared endpoints serving both versions and version-specific groups on one prefix, instead of duplicated controllers.

## Sources

- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/error-handling-api.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/openapi/overview.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/openapi/aspnetcore-openapi.md
- https://github.com/dotnet/aspnetcore/blob/bb89b39defbb67d060f285a5138cfb7aff413127/src/OpenApi/src/Extensions/OpenApiServiceCollectionExtensions.cs
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/performance/rate-limit.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/security/authorization/policies.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/security/webassembly/index.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/validation.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/minimal-apis.md
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Program.cs
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Catalog.API/Apis/CatalogApi.cs
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Infrastructure/Idempotency/RequestManager.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/api-guidelines/nullability.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-aspnetcore/skills/dotnet-webapi/SKILL.md
