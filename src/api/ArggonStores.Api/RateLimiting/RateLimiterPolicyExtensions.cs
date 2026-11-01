using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Api.RateLimiting;

/// <summary>
/// Registers the application's rate limiting policies. Extracted from the
/// composition root (Program.cs) so that the partition/keying infrastructure
/// lives next to the policy definitions (task-issue-38).
/// </summary>
public static class RateLimiterPolicyExtensions
{
    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services)
    {
        // Shared limiter instances for the chained storefront payment-preference
        // policy. Token limiters must be shared across IPs and IP limiters across
        // tokens, so they cannot be owned (and disposed) by a single partition —
        // hence the non-owning chained wrapper and the singleton store.
        services.AddSingleton<StorefrontPaymentPreferenceLimiterStore>();
        services.AddSingleton<IOrderTokenPartitionValidator, OrderTokenPartitionValidator>();

        // The clock for the fixed-window limiters. The framework limiters read
        // the wall clock internally and expose no TimeProvider seam, so the app
        // hosts <see cref="TimeProviderFixedWindowRateLimiter"/> instead and takes
        // the clock from DI: TimeProvider.System here (identical production
        // behavior), a FakeTimeProvider in tests driving window expiry
        // deterministically (spec-test-suite-determinism-129). TryAdd keeps any
        // clock a host already registered.
        services.TryAddSingleton(TimeProvider.System);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(RateLimitPolicies.Login, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "Login", 5, 15));

            // Session bootstrap: every storefront/POS hard load exchanges its refresh
            // cookie at /api/account/refresh or /api/auth/refresh, so these endpoints
            // must NOT draw from the Login credential budget — 10 page loads used to
            // exhaust the 10/15 min login window and lock the shopper out of signing
            // in (bug-storefront-session-budgets-lockout). The refresh token is a
            // 256-bit random value, so brute force is infeasible and the limiter's job
            // is bounding rotation writes (DB + JWT signing) instead. Deliberately
            // generous 60/60s sliding per IP: a shopper reloading fast, or several
            // shoppers behind one NAT, stay far below it, while a refresh loop is
            // still capped at 1 request/second.
            options.AddPolicy(RateLimitPolicies.SessionRefresh, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "SessionRefresh", 60, 60));

            options.AddPolicy(RateLimitPolicies.Register, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "Register", 10, 15));

            options.AddPolicy(RateLimitPolicies.PaymentPreference, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "PaymentPreference", 30, 15));

            options.AddPolicy(RateLimitPolicies.Cart, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "Cart", 60, 15));

            // Order creation is an anonymous, stock-deducting write; the sliding window
            // avoids the fixed-window 2x burst at window edges.
            options.AddPolicy(RateLimitPolicies.Order, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "Order", 10, 60));

            // Storefront payment-preference: the order token is identity-like (NAT-immune)
            // but must resolve to an existing order before it can become a partition key —
            // raw, unbounded header values never create partitions (memory-DoS guard).
            // The chained limiter enforces both the per-token window and the per-IP
            // window, so a client cycling many valid tokens is still capped by its IP.
            options.AddPolicy(RateLimitPolicies.StorefrontPaymentPreference, context =>
                context.RequestServices.GetRequiredService<StorefrontPaymentPreferenceLimiterStore>()
                    .CreateChainedPartition(
                        context,
                        ResolveConfig(context),
                        context.RequestServices.GetRequiredService<IOrderTokenPartitionValidator>()));

            // Antiforgery token issuance (task-issue-9): every call stores a new
            // antiforgery cookie, so an unthrottled loop inflates cookies on the
            // client and burns server crypto. The original 10/60s budget assumed one
            // token per "session restore / mutation batch", but a real hard load
            // fetches one for the session bootstrap and one per mutation, so ~3 page
            // loads exhausted it and every later mutation went without CSRF
            // (bug-storefront-session-budgets-lockout). Raised to a 60/60s sliding
            // per-IP budget: one token per page load stays far below it, while a
            // cookie-inflation loop is still capped at 1 request/second.
            options.AddPolicy(RateLimitPolicies.Antiforgery, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "Antiforgery", 60, 60));

            // Anonymous public reads (storefront catalog, public stores, marketplace
            // search): one shared, deliberately generous per-IP budget. The sliding
            // window smooths the fixed-window 2x burst at window edges for bursty
            // catalog browsing.
            options.AddPolicy(RateLimitPolicies.PublicRead, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "PublicRead", 100, 60));

            // Generous budget for authenticated customer API usage (address book, orders):
            // protects the endpoints from runaway clients without disturbing normal shoppers.
            options.AddPolicy(RateLimitPolicies.AuthenticatedApi, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "AuthenticatedApi", 100, 15));

            // MercadoPago webhook receiver (task-decide-rate-limiting-for-mercadopago-webhook-endpoint):
            // deliberately GENEROUS per-IP budget (100/min). Legitimate MercadoPago
            // re-deliveries and retries stay far below it, so payment reconciliation is
            // never disturbed; a flood from one IP is capped with 429 and MercadoPago
            // re-delivers later. Signature validation remains the PRIMARY defense — this
            // limiter is only a secondary flood cap. Sliding window smooths the
            // fixed-window 2x burst at window edges, matching the Order/Antiforgery
            // policies that also face bursty non-interactive traffic.
            options.AddPolicy(RateLimitPolicies.Webhook, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "Webhook", 100, 60));

            // Merchant data export (#1002): expensive, sensitive dump. Strict per-store
            // (fallback IP) budget — 5 exports / 15 minutes. Protects against scraping
            // while leaving room for a Manager who retries a download.
            options.AddPolicy(RateLimitPolicies.DataExport, context =>
            {
                var section = ResolveConfig(context).GetSection("RateLimiting:DataExport");
                var (ws, wm, pl) = ReadRateLimitConfig(section, defaultPermits: 5, defaultWindowMinutes: 15, defaultWindowSeconds: 0);
                var window = ws > 0 ? TimeSpan.FromSeconds(ws) : TimeSpan.FromMinutes(wm);
                var timeProvider = context.RequestServices.GetRequiredService<TimeProvider>();
                var storeId = context.User?.FindFirst("StoreId")?.Value;
                var key = !string.IsNullOrEmpty(storeId) ? "store:" + storeId : "ip:" + ResolveClientIp(context);
                return RateLimitPartition.Get(
                    key,
                    _ => new TimeProviderFixedWindowRateLimiter(
                        new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = pl,
                            Window = window,
                            QueueLimit = 0
                        },
                        timeProvider));
            });


            // Seller subscription preapproval start (#973 S3a Security P2-4): strict per-store
            // (fallback IP) budget — 5 starts / 15 minutes. Double-submit / scrape guard; Manager
            // retries still fit. Idempotency key + FOR UPDATE remain the primary race defenses.
            options.AddPolicy(RateLimitPolicies.BillingPreapproval, context =>
            {
                var section = ResolveConfig(context).GetSection("RateLimiting:BillingPreapproval");
                var (ws, wm, pl) = ReadRateLimitConfig(section, defaultPermits: 5, defaultWindowMinutes: 15, defaultWindowSeconds: 0);
                var window = ws > 0 ? TimeSpan.FromSeconds(ws) : TimeSpan.FromMinutes(wm);
                var timeProvider = context.RequestServices.GetRequiredService<TimeProvider>();
                var storeId = context.User?.FindFirst("StoreId")?.Value;
                var key = !string.IsNullOrEmpty(storeId) ? "store:" + storeId : "ip:" + ResolveClientIp(context);
                return RateLimitPartition.Get(
                    key,
                    _ => new TimeProviderFixedWindowRateLimiter(
                        new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = pl,
                            Window = window,
                            QueueLimit = 0
                        },
                        timeProvider));
            });

            // #1093 S4 / F15 — per-principal (oid from bearer payload, else IP) budget on admin writes.
            // Defaults: 20 writes / 15 minutes. Numeric thresholds tuned in S4; override via RateLimiting:PlatformAdminWrite.
            options.AddPolicy(RateLimitPolicies.PlatformAdminWrite, context =>
            {
                var section = ResolveConfig(context).GetSection("RateLimiting:PlatformAdminWrite");
                var (ws, wm, pl) = ReadRateLimitConfig(section, defaultPermits: 20, defaultWindowMinutes: 15, defaultWindowSeconds: 0);
                var window = ws > 0 ? TimeSpan.FromSeconds(ws) : TimeSpan.FromMinutes(wm);
                var timeProvider = context.RequestServices.GetRequiredService<TimeProvider>();
                var principal = TryPeekBearerOid(context) ?? ("ip:" + ResolveClientIp(context));
                return RateLimitPartition.Get(
                    "pa-write:" + principal,
                    _ => new TimeProviderFixedWindowRateLimiter(
                        new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = pl,
                            Window = window,
                            QueueLimit = 0
                        },
                        timeProvider));
            });

            options.OnRejected = async (context, cancellationToken) =>
            {
                var policyName = context.HttpContext.GetEndpoint()?.Metadata
                    .GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? RateLimitPolicies.Default;

                var sectionName = policyName.EndsWith("Policy", StringComparison.Ordinal)
                    ? policyName[..^"Policy".Length]
                    : policyName;

                var section = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>()
                    .GetSection($"RateLimiting:{sectionName}");
                var (ws, wm, _) = ReadRateLimitConfig(section, defaultPermits: 0, defaultWindowMinutes: 15, defaultWindowSeconds: 0);

                // Policies with sub-partitions (e.g. StorefrontPaymentPreference:Token|Ip)
                // keep their windows in the sub-sections; sliding-window limiters don't
                // emit Retry-After metadata, so fall back to the configured window.
                if (ws <= 0)
                {
                    ws = section.GetSection("Token").GetValue<int>("WindowSeconds");
                }

                var retryAfterSeconds = ws > 0 ? ws : wm * 60;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    retryAfterSeconds = (int)retryAfter.TotalSeconds;
                }

                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString();

                var waitText = retryAfterSeconds < 60
                    ? $"{retryAfterSeconds} segundos"
                    : $"{retryAfterSeconds / 60} {(retryAfterSeconds / 60 == 1 ? "minuto" : "minutos")}";
                var response = new { error = $"Demasiados intentos. Intentá nuevamente en {waitText}", retryAfter = retryAfterSeconds };
                await context.HttpContext.Response.WriteAsJsonAsync(response, cancellationToken);
            };
        });

        return services;
    }

    private static IConfiguration ResolveConfig(HttpContext context) =>
        context.RequestServices.GetRequiredService<IConfiguration>();

    /// <summary>
    /// Shared raw read of the <c>RateLimiting:&lt;policy&gt;</c> window/limit keys,
    /// deduplicating the per-policy configuration access (task-issue-38). Each
    /// policy kind applies its own defaults on top of the raw values.
    /// </summary>
    private static (int WindowSeconds, int WindowMinutes, int PermitLimit) ReadRateLimitConfig(
        IConfigurationSection section,
        int defaultPermits,
        int defaultWindowMinutes,
        int defaultWindowSeconds) =>
        (section.GetValue<int?>("WindowSeconds") ?? defaultWindowSeconds,
         section.GetValue<int>("WindowMinutes", defaultWindowMinutes),
         section.GetValue<int?>("PermitLimit") ?? defaultPermits);

    private static RateLimitPartition<string> CreateFixedWindowPartition(
        HttpContext context,
        IConfiguration config,
        string sectionName,
        int defaultPermits,
        int defaultWindowMinutes)
    {
        var section = config.GetSection($"RateLimiting:{sectionName}");
        var (ws, wm, pl) = ReadRateLimitConfig(section, defaultPermits, defaultWindowMinutes, defaultWindowSeconds: 0);
        var window = ws > 0 ? TimeSpan.FromSeconds(ws) : TimeSpan.FromMinutes(wm);
        var timeProvider = context.RequestServices.GetRequiredService<TimeProvider>();

        return RateLimitPartition.Get(
            ResolveClientIp(context),
            _ => new TimeProviderFixedWindowRateLimiter(
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = pl,
                    Window = window,
                    QueueLimit = 0
                },
                timeProvider));
    }

    private static RateLimitPartition<string> CreateSlidingWindowPartition(
        HttpContext context,
        IConfiguration config,
        string sectionName,
        int defaultPermits,
        int defaultWindowSeconds)
    {
        var section = config.GetSection($"RateLimiting:{sectionName}");
        var (ws, _, pl) = ReadRateLimitConfig(section, defaultPermits, defaultWindowMinutes: 0, defaultWindowSeconds);
        var window = TimeSpan.FromSeconds(ws > 0 ? ws : defaultWindowSeconds);
        var permits = pl > 0 ? pl : defaultPermits;

        return RateLimitPartition.GetSlidingWindowLimiter(
            ResolveClientIp(context),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = window,
                SegmentsPerWindow = 4,
                QueueLimit = 0
            });
    }

    /// <summary>
    /// Best-effort oid from an unvalidated JWT payload for rate-limit partitioning only
    /// (UseRateLimiter runs before UseAuthentication). Not an authentication decision.
    /// </summary>
    private static string? TryPeekBearerOid(HttpContext context)
    {
        var auth = context.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(auth) || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return null;
        var token = auth["Bearer ".Length..].Trim();
        var parts = token.Split('.');
        if (parts.Length < 2)
            return null;
        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            switch (payload.Length % 4)
            {
                case 2: payload += "=="; break;
                case 3: payload += "="; break;
            }
            var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("oid", out var oid) && oid.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                var v = oid.GetString();
                return string.IsNullOrWhiteSpace(v) ? null : v;
            }
        }
        catch
        {
            // Malformed token → fall back to IP partition.
        }
        return null;
    }

    private static string ResolveClientIp(HttpContext context)
    {
        // Forwarded Headers Middleware (see ForwardedHeadersExtensions) already
        // mapped X-Forwarded-For into Connection.RemoteIpAddress for requests
        // coming through trusted proxies. Manual header parsing here would let
        // untrusted clients spoof their rate-limit partition, so partitioning
        // always uses the connection's resolved remote address.
        return context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
    }
}

/// <summary>
/// Singleton store for the shared limiter instances backing the chained
/// storefront payment-preference policy. Moved out of <c>Program</c>'s static
/// fields into DI so tests can isolate state and the growth/pruning policy has
/// a real owner (task-issue-38).
/// </summary>
/// <remarks>
/// The clock comes from DI (<see cref="TimeProvider.System"/> by default — see
/// <see cref="AddAppRateLimiting"/>): the IP limiter is hosted in
/// <see cref="TimeProviderFixedWindowRateLimiter"/> (same trade the fixed-window
/// policies already made), and the prune gate measures elapsed time on the same
/// clock. The token limiter stays the built-in <see cref="SlidingWindowRateLimiter"/>
/// — no clock-aware sliding equivalent exists, and its window semantics must not
/// change; its prune eligibility still reads the built-in's wall-clock
/// <see cref="RateLimiter.IdleDuration"/>.
/// </remarks>
public sealed class StorefrontPaymentPreferenceLimiterStore
{
    /// <summary>
    /// Minimum delay between full prune sweeps. The sweep is O(n) per map and
    /// IPv6 rotation keeps new partitions arriving on every request, so an
    /// unguarded sweep would cost O(n) per request (task-issue-39); gating it
    /// bounds the cost to one sweep per interval regardless of request rate.
    /// </summary>
    internal const int PruneMinIntervalMilliseconds = 1_000;

    private readonly TimeProvider _timeProvider;

    // Anchor for the prune-gate clock: elapsed milliseconds since construction,
    // the same uptime-delta semantics Environment.TickCount64 provides.
    private readonly long _gateStartTimestamp;

    private long _lastPruneMilliseconds;

    public StorefrontPaymentPreferenceLimiterStore(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        _gateStartTimestamp = timeProvider.GetTimestamp();
    }

    // Internal for tests: prune behavior is timing-dependent and is pinned by
    // driving these maps directly (InternalsVisibleTo ArggonStores.Tests).
    internal ConcurrentDictionary<string, RateLimiter> TokenLimiters { get; } = new();
    internal ConcurrentDictionary<string, RateLimiter> IpLimiters { get; } = new();
    internal ConcurrentDictionary<string, RateLimiter> PartitionLimiters { get; } = new();

    public RateLimitPartition<string> CreateChainedPartition(
        HttpContext context,
        IConfiguration config,
        IOrderTokenPartitionValidator validator)
    {
        var tokenSection = config.GetSection("RateLimiting:StorefrontPaymentPreference:Token");
        var ipSection = config.GetSection("RateLimiting:StorefrontPaymentPreference:Ip");

        var tokenPermits = tokenSection.GetValue("PermitLimit", 10);
        var tokenWindow = TimeSpan.FromSeconds(tokenSection.GetValue("WindowSeconds", 60));
        var ipPermits = ipSection.GetValue("PermitLimit", 30);
        // WindowSeconds keeps the IP window symmetric with the token window (and
        // testable at sub-minute granularity); WindowMinutes is the default shape.
        var ipWindowSeconds = ipSection.GetValue("WindowSeconds", 0);
        var ipWindow = ipWindowSeconds > 0
            ? TimeSpan.FromSeconds(ipWindowSeconds)
            : TimeSpan.FromMinutes(ipSection.GetValue("WindowMinutes", 15));

        var ip = context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        var headerToken = context.Request.Headers["X-Order-Token"].FirstOrDefault();
        var validatedToken = validator.TryGetValidatedOrderToken(context, headerToken);

        // Composite partition key: "ip:<ip>" or "ip:<ip>|token:<token>".
        // Parsed IP addresses cannot contain '|', so the shapes never collide.
        // Without a validated token only the IP partition applies; the endpoint's
        // own token check still runs and rejects afterwards.
        var key = validatedToken is null ? $"ip:{ip}" : $"ip:{ip}|token:{validatedToken}";

        return RateLimitPartition.Get(key, _ =>
        {
            // Wrappers are cached under our own keyed dictionary so their growth
            // is bounded by the same idle-prune as the inner limiters. The
            // middleware's DefaultPartitionedRateLimiter does heartbeat and evicts
            // idle (>10s) partitions in .NET 10, but it must not dispose our shared
            // inner limiters — hence the non-owning wrappers and this own prune.
            var limiter = PartitionLimiters.GetOrAdd(key, _ =>
            {
                var ipLimiter = IpLimiters.GetOrAdd(
                    ip,
                    static (_, o) => new TimeProviderFixedWindowRateLimiter(new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = o.Permits,
                        Window = o.Window,
                        QueueLimit = 0
                    }, o.TimeProvider),
                    (Permits: ipPermits, Window: ipWindow, TimeProvider: _timeProvider));

                if (validatedToken is null)
                {
                    return new NonOwningRateLimiter(ipLimiter);
                }

                var tokenLimiter = TokenLimiters.GetOrAdd(
                    validatedToken,
                    static (_, o) => new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = o.Permits,
                        Window = o.Window,
                        SegmentsPerWindow = 4,
                        QueueLimit = 0
                    }),
                    (Permits: tokenPermits, Window: tokenWindow));

                // IP limiter FIRST: its fixed-window lease replenishes on dispose,
                // while a sliding-window lease does not — so chaining token-second
                // means an IP-window rejection can never permanently cost the
                // token window a permit, and when the IP window rejects, its lease
                // (with Retry-After metadata) is what the caller sees.
                return new NonOwningChainedRateLimiter(ipLimiter, tokenLimiter);
            });

            // Opportunistic cleanup: token, IP and wrapper partitions accumulate
            // over the process lifetime; drop entries idle for more than twice
            // their window. A raced removal at worst restarts a fresh partition.
            // The sweep itself is O(n), so it is gated to at most one run per
            // interval — see <see cref="PruneIdleLimiters"/> (task-issue-39).
            PruneIdleLimiters(ipWindow, tokenWindow, GateMilliseconds());

            return limiter;
        });
    }

    /// <summary>
    /// Elapsed milliseconds on the store's clock since construction — the same
    /// monotonic uptime-delta semantics <see cref="Environment.TickCount64"/>
    /// provides, sourced from the injected <see cref="TimeProvider"/> so tests
    /// can drive the gate with a fake clock.
    /// </summary>
    private long GateMilliseconds() => (long)_timeProvider.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;

    /// <summary>
    /// Removes limiter entries idle for more than twice their window, sweeping
    /// each map at most once every <see cref="PruneMinIntervalMilliseconds"/>.
    /// <paramref name="nowMilliseconds"/> is elapsed time on the store's clock
    /// (<see cref="TimeProvider.System"/> in production, so uptime deltas
    /// equivalent to <see cref="Environment.TickCount64"/>); tests inject a
    /// controlled value. Concurrent callers may race on the timestamp — the
    /// worst case is one extra bounded sweep.
    /// </summary>
    internal void PruneIdleLimiters(TimeSpan ipWindow, TimeSpan tokenWindow, long nowMilliseconds)
    {
        if (nowMilliseconds - _lastPruneMilliseconds < PruneMinIntervalMilliseconds)
        {
            return;
        }

        _lastPruneMilliseconds = nowMilliseconds;

        RemoveIdleEntries(PartitionLimiters, ipWindow * 2);
        RemoveIdleEntries(IpLimiters, ipWindow * 2);
        RemoveIdleEntries(TokenLimiters, tokenWindow * 2);
    }

    private static void RemoveIdleEntries(ConcurrentDictionary<string, RateLimiter> limiters, TimeSpan idleThreshold)
    {
        foreach (var (key, limiter) in limiters)
        {
            // IdleDuration is null while the limiter's window is still live and
            // measures time since that window expired afterwards, so an entry is
            // droppable roughly three windows after its last request. A limiter
            // never acquired reports time since creation and carries no budget
            // state, so recreating it later is lossless.
            if (limiter.IdleDuration is { } idle && idle > idleThreshold)
            {
                limiters.TryRemove(KeyValuePair.Create(key, limiter));
            }
        }
    }
}

/// <summary>
/// Validates that an order token from the <c>X-Order-Token</c> header resolves
/// to an existing order, so it is safe to use as a bounded rate-limit partition
/// key.
/// </summary>
public interface IOrderTokenPartitionValidator
{
    /// <summary>
    /// Returns the header token only when it resolves to an existing order.
    /// </summary>
    string? TryGetValidatedOrderToken(HttpContext context, string? headerToken);
}

/// <summary>
/// Default implementation backed by <see cref="IMemoryCache"/> and a single
/// synchronous indexed query. Positive results are cached for 5 minutes and
/// negative results for a short TTL (task-issue-39), so garbage-token floods
/// cost one query per token per TTL instead of one query per request. The
/// lookup is a single synchronous indexed query: partition functions are
/// synchronous by design (no async overload in <see cref="RateLimiterOptions"/>),
/// the query is the same one the endpoint performs anyway, and ASP.NET Core has
/// no SynchronizationContext, so the synchronous call is safe here.
/// </summary>
public sealed class OrderTokenPartitionValidator(IMemoryCache cache) : IOrderTokenPartitionValidator
{
    private static readonly TimeSpan PositiveCacheDuration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Short TTL for tokens known NOT to resolve to an order (task-issue-39):
    /// bounds the PostgreSQL load of garbage-token floods to one query per token
    /// per TTL instead of one query per request. Kept far below the positive TTL
    /// so a token created moments earlier is partition-valid almost immediately;
    /// until then its requests still succeed (the endpoint validates the token
    /// itself) and merely partition on the client IP.
    /// </summary>
    internal static readonly TimeSpan NegativeCacheDuration = TimeSpan.FromSeconds(2);

    public string? TryGetValidatedOrderToken(HttpContext context, string? headerToken)
    {
        if (string.IsNullOrWhiteSpace(headerToken) || headerToken.Length > 128)
        {
            return null;
        }

        var cacheKey = $"validated-order-token:{headerToken}";
        if (cache.TryGetValue(cacheKey, out bool? cached) && cached.HasValue)
        {
            return cached.Value ? headerToken : null;
        }

        // ADR-0008 / #1006 S2: rate-limit partition runs with no store subdomain.
        // Narrow platform lookup: equality on EcommerceOrder.OrderToken (stored token,
        // not a hash) → StoreId; existence is StoreId != null.
        var tenant = context.RequestServices.GetRequiredService<ITenantContext>();
        var db = context.RequestServices.GetRequiredService<PosDbContext>();
        Guid? storeId;
        using (tenant.RunAsPlatform("order-token-partition-resolve-store"))
        {
            storeId = db.EcommerceOrders
                .AsNoTracking()
                .Where(o => o.OrderToken == headerToken)
                .Select(o => (Guid?)o.StoreId)
                .FirstOrDefault();
        }

        var exists = storeId.HasValue;
        cache.Set(cacheKey, exists, exists ? PositiveCacheDuration : NegativeCacheDuration);
        return exists ? headerToken : null;
    }
}
