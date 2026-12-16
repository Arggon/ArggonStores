# A5 Reference architecture and composition harvest

Scope: dotnet/eShop, dotnet/eShopSupport, dotnet/extensions, and microsoft/aspire, harvested for ArggonStores layering, integration events, API versioning, options validation, resilience, service discovery, ServiceDefaults, Aspire testing, health checks, telemetry defaults, and support and AI structure.

## Sources

- dotnet/eShop, branch main, SHA f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd, via `gh api repos/dotnet/eShop/commits/main`.
- dotnet/eShopSupport, branch main, SHA 1a772ff84f750167c020fc8b678b7433290ba783, via `gh api repos/dotnet/eShopSupport/commits/main`.
- dotnet/extensions, branch main, SHA 9eefbcf86df73ba2d9774c16e616b3a3bf89c669, via `gh api repos/dotnet/extensions/commits/main`.
- microsoft/aspire, branch main, SHA 167f725b7aed33b6f088bf1dbed1a4866f850cb1, via `gh api repos/microsoft/aspire/commits/main`.
- Redirect proven explicitly: dotnet/aspire moved to microsoft/aspire via API redirect, because an unauthenticated `curl -sI https://api.github.com/repos/dotnet/aspire` returned HTTP 301 with `location: https://api.github.com/repositories/696529789`, and that repository id resolves to full_name microsoft/aspire with url https://api.github.com/repos/microsoft/aspire, so no finding below cites the former name as a source repository and every Aspire source URL uses microsoft/aspire at the pinned SHA above.
- Method: `gh auth status` first with exit 0 for account Arggon, then shallow sparse clones and `gh api` reads only under /tmp/opencode/dotnet-research/a5/, with every quote checked against the checked-out file at the pinned SHA before inclusion.

## Findings

### 1. Aspire canonical repository is microsoft/aspire after the API redirect

source: https://github.com/microsoft/aspire/blob/167f725b7aed33b6f088bf1dbed1a4866f850cb1/src/Aspire.Hosting.Testing/DistributedApplicationTestingBuilder.cs
path: api.github.com/repos/microsoft/aspire (repository id 696529789, reached by the 301 redirect from the former dotnet/aspire API endpoint)
quote:
>   "id": 696529789,
>   "name": "aspire",
>   "full_name": "microsoft/aspire",
why: ArggonStores must pin and cite microsoft/aspire rather than the former dotnet/aspire name so that future harvests keep resolving the same repository.
applies_to: repo-wide

### 2. Ordering domain project stays free of infrastructure references

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Domain/Ordering.Domain.csproj
path: src/Ordering.Domain/Ordering.Domain.csproj
quote:
>     <PackageReference Include="MediatR" />
why: ArggonStores can keep aggregates and domain events in ArggonStores.Domain depending only on MediatR-shaped contracts while EF Core stays in the infrastructure project.
applies_to: src/api/ArggonStores.Domain

### 3. Ordering API composes Domain, Infrastructure, EventBus, and ServiceDefaults as project references

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Ordering.API.csproj
path: src/Ordering.API/Ordering.API.csproj
quote:
>     <ProjectReference Include="..\Ordering.Domain\Ordering.Domain.csproj" />
>     <ProjectReference Include="..\Ordering.Infrastructure\Ordering.Infrastructure.csproj" />
why: ArggonStores can mirror this composition root shape so the API project wires Application, Domain, Infrastructure, and ServiceDefaults without leaking infrastructure types into the domain project.
applies_to: src/api/ArggonStores.Api, src/api/ArggonStores.Application, src/api/ArggonStores.Domain, src/api/ArggonStores.Infrastructure

### 4. MediatR pipeline registers logging, validation, and transaction behaviors in order

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Extensions/Extensions.cs
path: src/Ordering.API/Extensions/Extensions.cs
quote:
>             cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
>             cfg.AddOpenBehavior(typeof(ValidatorBehavior<,>));
>             cfg.AddOpenBehavior(typeof(TransactionBehavior<,>));
why: ArggonStores can adopt this behavior order so validation runs before a transaction opens and transaction handling stays central instead of repeated in every handler.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Api

### 5. Domain events dispatch before SaveChanges inside the same unit of work

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Infrastructure/OrderingContext.cs
path: src/Ordering.Infrastructure/OrderingContext.cs
quote:
>         await _mediator.DispatchDomainEventsAsync(this);
why: ArggonStores can dispatch domain events before committing so handler side effects on the same scoped DbContext join the single transaction that SaveEntitiesAsync commits.
applies_to: src/api/ArggonStores.Infrastructure, src/api/ArggonStores.Domain

### 6. Transaction behavior publishes outbox events after commit inside the execution strategy

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Application/Behaviors/TransactionBehavior.cs
path: src/Ordering.API/Application/Behaviors/TransactionBehavior.cs
quote:
>                 await _orderingIntegrationEventService.PublishEventsThroughEventBusAsync(transactionId);
why: ArggonStores can separate committing aggregates from publishing integration events by transaction id so the outbox drain stays owned by one pipeline behavior.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Infrastructure

### 7. Integration event log table is modeled inside the ordering DbContext

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Infrastructure/OrderingContext.cs
path: src/Ordering.Infrastructure/OrderingContext.cs
quote:
>         modelBuilder.UseIntegrationEventLogs();
why: ArggonStores can store pending MercadoPago and order events in the same database as the aggregates so an event and its state change commit atomically.
applies_to: src/api/ArggonStores.Infrastructure

### 8. Publishing marks each outbox entry in-progress, published, or failed

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Application/IntegrationEvents/OrderingIntegrationEventService.cs
path: src/Ordering.API/Application/IntegrationEvents/OrderingIntegrationEventService.cs
quote:
>                 await _eventLogService.MarkEventAsInProgressAsync(logEvt.EventId);
>                 await _eventBus.PublishAsync(logEvt.IntegrationEvent);
>                 await _eventLogService.MarkEventAsPublishedAsync(logEvt.EventId);
why: ArggonStores can make webhook and payment event delivery resumable and auditable by persisting each publish state transition before moving to the next pending event.
applies_to: src/api/ArggonStores.Infrastructure, src/api/ArggonStores.Application

### 9. New integration events enqueue against the current transaction

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Application/IntegrationEvents/OrderingIntegrationEventService.cs
path: src/Ordering.API/Application/IntegrationEvents/OrderingIntegrationEventService.cs
quote:
>         await _eventLogService.SaveEventAsync(evt, _orderingContext.GetCurrentTransaction());
why: ArggonStores can guarantee that a handler failure or rollback also discards the pending event because enqueueing rides on the ambient transaction instead of a separate save.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Infrastructure

### 10. Event bus subscriptions are typed event to handler pairs

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Extensions/Extensions.cs
path: src/Ordering.API/Extensions/Extensions.cs
quote:
>         eventBus.AddSubscription<GracePeriodConfirmedIntegrationEvent, GracePeriodConfirmedIntegrationEventHandler>();
>         eventBus.AddSubscription<OrderStockConfirmedIntegrationEvent, OrderStockConfirmedIntegrationEventHandler>();
why: ArggonStores can register each cross-service event with its single handler at composition time so missing subscriptions fail fast and handling stays discoverable in one place.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Api

### 11. API versioning reports supported and deprecated versions on every response

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.API/Program.cs
path: src/Ordering.API/Program.cs
quote:
>     options.ReportApiVersions = true;
why: ArggonStores public clients can discover supported and deprecated versions from response headers while the API evolves without guessing from the OpenAPI document alone.
applies_to: src/api/ArggonStores.Api

### 12. Catalog maps shared endpoints plus version-specific groups on one route prefix

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Catalog.API/Apis/CatalogApi.cs
path: src/Catalog.API/Apis/CatalogApi.cs
quote:
>         var api = vApi.MapGroup("api/catalog").HasApiVersion(1, 0).HasApiVersion(2, 0);
>         var v1 = vApi.MapGroup("api/catalog").HasApiVersion(1, 0);
>         var v2 = vApi.MapGroup("api/catalog").HasApiVersion(2, 0);
why: ArggonStores can keep unchanged routes serving both versions while only changed routes fork to v1 or v2 handlers instead of duplicating whole controllers.
applies_to: src/api/ArggonStores.Api

### 13. ServiceDefaults turns on standard resilience and service discovery for every HttpClient by default

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/eShop.ServiceDefaults/Extensions.cs
path: src/eShop.ServiceDefaults/Extensions.cs
quote:
>             http.AddStandardResilienceHandler();
>             http.AddServiceDiscovery();
why: ArggonStores typed clients such as the MercadoPago client should inherit the same retry, circuit breaker, timeout, and endpoint-resolution defaults instead of each registering handlers by hand.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Infrastructure, src/shared/ArggonStores.Shared

### 14. Default liveness health check is tagged live

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/eShop.ServiceDefaults/Extensions.cs
path: src/eShop.ServiceDefaults/Extensions.cs
quote:
>             .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);
why: ArggonStores can separate process liveness from readiness by tagging the self check live so orchestrators restart only truly stuck processes while /health still gates traffic on dependencies.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Api

### 15. Health endpoints map readiness and liveness only in Development

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/eShop.ServiceDefaults/Extensions.cs
path: src/eShop.ServiceDefaults/Extensions.cs
quote:
>             app.MapHealthChecks("/health");
>             app.MapHealthChecks("/alive", new HealthCheckOptions
why: ArggonStores should keep the detailed health surface development-only by default and expose only the minimal probe shape that production orchestrators require.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Api, aspire/ArggonStores.AppHost/Program.cs

### 16. OTLP exporters enable only when the exporter endpoint is configured

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/eShop.ServiceDefaults/Extensions.cs
path: src/eShop.ServiceDefaults/Extensions.cs
quote:
>         var useOtlpExporter = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
why: ArggonStores can ship one binary for local and deployed runs because telemetry export activates from configuration instead of requiring a rebuild per environment.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, repo-wide

### 17. Standard resilience pipeline chains rate limiting, timeouts, retry, and circuit breaker

source: https://github.com/dotnet/extensions/blob/9eefbcf86df73ba2d9774c16e616b3a3bf89c669/src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/ResilienceHttpClientBuilderExtensions.StandardResilience.cs
path: src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/ResilienceHttpClientBuilderExtensions.StandardResilience.cs
quote:
>                 .AddRateLimiter(options.RateLimiter)
>                 .AddTimeout(options.TotalRequestTimeout)
>                 .AddRetryWithOptionalBudget(options.Retry)
why: ArggonStores outbound calls gain a bounded total budget around retries and a per-attempt timeout because the standard handler composes Polly v8 strategies behind Microsoft.Extensions.Http.Resilience instead of ad hoc retry loops.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Infrastructure, src/shared/ArggonStores.Shared

### 18. Standard resilience options default the per-attempt timeout to ten seconds

source: https://github.com/dotnet/extensions/blob/9eefbcf86df73ba2d9774c16e616b3a3bf89c669/src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/HttpStandardResilienceOptions.cs
path: src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/HttpStandardResilienceOptions.cs
quote:
>     public HttpTimeoutStrategyOptions AttemptTimeout { get; set; } = new()
>     {
>         Timeout = TimeSpan.FromSeconds(10),
why: ArggonStores should override the attempt and total timeouts per dependency such as MercadoPago rather than inheriting a generic ten-second attempt budget for slow payment calls.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Infrastructure

### 19. Cross-field resilience rules live in an IValidateOptions validator

source: https://github.com/dotnet/extensions/blob/9eefbcf86df73ba2d9774c16e616b3a3bf89c669/src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/Internal/Validators/HttpStandardResilienceOptionsCustomValidator.cs
path: src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/Internal/Validators/HttpStandardResilienceOptionsCustomValidator.cs
quote:
>         if (options.AttemptTimeout.Timeout > options.TotalRequestTimeout.Timeout)
why: ArggonStores options with interdependent fields such as billing retention windows should use a dedicated IValidateOptions<TOptions> validator instead of scattering guard clauses through handlers.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Infrastructure, src/shared/ArggonStores.Shared

### 20. Resilience options register with validate-on-start

source: https://github.com/dotnet/extensions/blob/9eefbcf86df73ba2d9774c16e616b3a3bf89c669/src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/ResilienceHttpClientBuilderExtensions.StandardResilience.cs
path: src/Libraries/Microsoft.Extensions.Http.Resilience/Resilience/ResilienceHttpClientBuilderExtensions.StandardResilience.cs
quote:
>         _ = builder.Services.AddOptionsWithValidateOnStart<HttpStandardResilienceOptions, HttpStandardResilienceOptionsCustomValidator>(optionsName);
why: ArggonStores should fail at startup on invalid payment, tax, or retention options instead of failing on the first request that touches the misconfigured dependency.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Api, src/api/ArggonStores.Infrastructure

### 21. Typed clients address services with the https+http service-discovery scheme

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/WebApp/Extensions/Extensions.cs
path: src/WebApp/Extensions/Extensions.cs
quote:
>         builder.Services.AddHttpClient<CatalogService>(o => o.BaseAddress = new("https+http://catalog-api"))
why: ArggonStores services should use logical https+http names for AppHost resources so endpoint selection follows Aspire service discovery instead of hardcoded ports.
applies_to: src/api/ArggonStores.Infrastructure, aspire/ArggonStores.AppHost/Program.cs

### 22. AppHost wires references and waits for dependencies before dependents start

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/eShop.AppHost/AppHost.cs
path: src/eShop.AppHost/AppHost.cs
quote:
>     .WithReference(orderDb).WaitFor(orderDb)
why: ArggonStores AppHost should declare WithReference plus WaitFor edges so the API starts only after its database and event bus are healthy instead of relying on retry loops at first use.
applies_to: aspire/ArggonStores.AppHost/Program.cs

### 23. Aspire testing builds the real AppHost through DistributedApplicationTestingBuilder

source: https://github.com/microsoft/aspire/blob/167f725b7aed33b6f088bf1dbed1a4866f850cb1/src/Aspire.Hosting.Testing/DistributedApplicationTestingBuilder.cs
path: src/Aspire.Hosting.Testing/DistributedApplicationTestingBuilder.cs
quote:
>     public static Task<IDistributedApplicationTestingBuilder> CreateAsync<TEntryPoint>(CancellationToken cancellationToken = default)
why: ArggonStores end-to-end tests should construct the production AppHost through DistributedApplicationTestingBuilder so resource wiring tested in CI matches the topology developers run locally.
applies_to: tests/ArggonStores.E2E.Tests, tests/ArggonStores.Api.Tests

### 24. Running applications expose a factory-created HttpClient per resource in tests

source: https://github.com/microsoft/aspire/blob/167f725b7aed33b6f088bf1dbed1a4866f850cb1/src/Aspire.Hosting.Testing/DistributedApplicationHostingTestingExtensions.cs
path: src/Aspire.Hosting.Testing/DistributedApplicationHostingTestingExtensions.cs
quote:
>     public static HttpClient CreateHttpClient(this DistributedApplication app, string resourceName, string? endpointName = default)
why: ArggonStores tests should obtain clients via CreateHttpClient on the running distributed application so they hit the assigned endpoints with resilience and service discovery already applied.
applies_to: tests/ArggonStores.E2E.Tests, tests/ArggonStores.Api.Tests

### 25. eShopSupport gates volumes and seed data on the E2E_TEST flag

source: https://github.com/dotnet/eShopSupport/blob/1a772ff84f750167c020fc8b678b7433290ba783/src/AppHost/Program.cs
path: src/AppHost/Program.cs
quote:
> var isE2ETest = builder.Configuration["E2E_TEST"] == "true";
why: ArggonStores AppHost should branch test data and persistent volumes on an explicit E2E_TEST configuration value so test runs stay disposable while local runs keep developer data.
applies_to: aspire/ArggonStores.AppHost/Program.cs, tests/ArggonStores.E2E.Tests

### 26. eShopSupport adds a Python inference resource beside .NET projects in the AppHost

source: https://github.com/dotnet/eShopSupport/blob/1a772ff84f750167c020fc8b678b7433290ba783/src/AppHost/Program.cs
path: src/AppHost/Program.cs
quote:
> var pythonInference = builder.AddPythonUvicornApp("python-inference",
>     Path.Combine("..", "PythonInference"), port: 62394);
why: ArggonStores should only adopt the polyglot AppHost extension pattern if a non-.NET sidecar becomes real, because every extra resource widens the local and CI startup surface.
applies_to: aspire/ArggonStores.AppHost/Program.cs

### 27. eShopSupport evaluates AI answers with a standalone console scorer, not a test framework

source: https://github.com/dotnet/eShopSupport/blob/1a772ff84f750167c020fc8b678b7433290ba783/src/Evaluator/Program.cs
path: src/Evaluator/Program.cs
quote:
> var questions = LoadEvaluationQuestions().OrderBy(q => q.QuestionId);
why: ArggonStores AI-assisted features should get a separate evaluation console that scores recorded answers against expected answers instead of asserting model output inside unit tests.
applies_to: repo-wide

### 28. Catalog options bind from configuration without a validator in eShop

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Catalog.API/Extensions/Extensions.cs
path: src/Catalog.API/Extensions/Extensions.cs
quote:
>         builder.Services.AddOptions<CatalogOptions>()
>             .BindConfiguration(nameof(CatalogOptions));
why: ArggonStores should treat this plain binding as the weaker local pattern and prefer the extensions validate-on-start pattern from finding 20 for payment and tax options.
applies_to: src/api/ArggonStores.Api, src/api/ArggonStores.Infrastructure

### 29. Outgoing HttpClient handler propagates the inbound bearer token

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/eShop.ServiceDefaults/HttpClientExtensions.cs
path: src/eShop.ServiceDefaults/HttpClientExtensions.cs
quote:
>                     request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
why: ArggonStores server-to-server calls that act on behalf of the signed-in user should forward the access token through one delegating handler instead of threading tokens through every service call.
applies_to: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Infrastructure

### 30. Command idempotency is checked through a persisted request record

source: https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Infrastructure/Idempotency/RequestManager.cs
path: src/Ordering.Infrastructure/Idempotency/RequestManager.cs
quote:
>     public async Task CreateRequestForCommandAsync<T>(Guid id)
why: ArggonStores payment and checkout commands should record the client request id before applying effects so provider retries and webhook redeliveries cannot double-charge or double-fulfill an order.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Infrastructure

## Conflicts and non-applicable

- Resilience default conflict: eShop ServiceDefaults finding 13 enables AddStandardResilienceHandler for all HttpClients through ConfigureHttpClientDefaults, while the local ArggonStores.ServiceDefaults currently registers only service discovery on HttpClient defaults, so adopting finding 13 changes behavior for every existing typed client at once and must be rolled out per client or with explicit options overrides rather than by silently inheriting generic timeouts.
- Options validation conflict: eShop finding 28 binds CatalogOptions, PaymentOptions, and BackgroundTaskOptions with BindConfiguration and no IValidateOptions validator, while dotnet/extensions findings 19 and 20 validate options and fail on start, so ArggonStores should follow the extensions pattern for money-affecting options and treat the eShop pattern as applicable only to inert display options.
- Domain event timing tradeoff stated in the eShop source itself: dispatching before SaveChanges joins handler writes into one transaction, whereas dispatching after commit needs compensating actions for handler failures, so ArggonStores must pick per aggregate and not mix both timings for the same event.
- Testing approach conflict: microsoft/aspire finding 23 builds the whole AppHost through DistributedApplicationTestingBuilder, while eShop functional tests instead use WebApplicationFactory<Program> with a hand-built minimal DistributedApplication fixture in tests/Ordering.FunctionalTests/OrderingApiFixture.cs that starts only Postgres and Identity.API, so full-topology E2E tests fit the first approach and single-API functional tests fit the second.
- Health endpoint conflict: eShop and eShopSupport map /health and /alive only in Development, while the eShop AppHost also attaches WithHttpHealthCheck("/health") to resources, so ArggonStores must confirm its production probe path exists before copying both behaviors together.
- Service discovery naming conflict: eShop WebApp uses https+http logical names per finding 21, while eShopSupport Backend addresses Python inference with a plain http://python-inference base address, so ArggonStores should standardize on the https+http logical form for .NET resources and treat the plain form as a polyglot-endpoint exception.
- Non-applicable here: RabbitMQ EventBus transport, Redis basket state, YARP mobile BFF, Foundry and Ollama catalog embeddings, Qdrant semantic search, and the PythonInference sidecar are eShop or eShopSupport sample topologies with no counterpart requirement in ArggonStores today, so only their composition patterns transfer, not the resources themselves.

## Validation log

- gh auth status returned exit 0 with account Arggon before any repository read.
- Pinned SHAs recorded in Sources come from gh api repos/<owner>/<repo>/commits/main for dotnet/eShop, dotnet/eShopSupport, dotnet/extensions, and microsoft/aspire.
- Redirect evidence comes from curl -sI https://api.github.com/repos/dotnet/aspire returning HTTP 301 to https://api.github.com/repositories/696529789 and that id resolving to full_name microsoft/aspire.
- Every finding quote was read from a shallow sparse clone under /tmp/opencode/dotnet-research/a5/ at the pinned SHA and checked with grep -n before writing.
- rg -c "^source:" docs/research/dotnet-org/a5-reference-architecture.md = 30
- wc -l docs/research/dotnet-org/a5-reference-architecture.md = 322
- git status --porcelain = ?? docs/research/
