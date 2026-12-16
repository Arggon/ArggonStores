using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Api.RateLimiting;

public static class RateLimiterPolicyExtensions
{
    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services)
    {
        services.AddSingleton<StorefrontPaymentPreferenceLimiterStore>();
        services.AddSingleton<IOrderTokenPartitionValidator, OrderTokenPartitionValidator>();
        services.TryAddSingleton<IRateLimitPartitionKeyResolver, RemoteIpRateLimitPartitionKeyResolver>();

        services.TryAddSingleton(TimeProvider.System);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(RateLimitPolicies.Login, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "Login", 5, 15));

            options.AddPolicy(RateLimitPolicies.SessionRefresh, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "SessionRefresh", 60, 60));

            options.AddPolicy(RateLimitPolicies.Register, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "Register", 10, 15));

            options.AddPolicy(RateLimitPolicies.PaymentPreference, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "PaymentPreference", 30, 15));

            options.AddPolicy(RateLimitPolicies.Cart, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "Cart", 60, 15));

            options.AddPolicy(RateLimitPolicies.Order, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "Order", 10, 60));

            options.AddPolicy(RateLimitPolicies.StorefrontPaymentPreference, context =>
                context.RequestServices.GetRequiredService<StorefrontPaymentPreferenceLimiterStore>()
                    .CreateChainedPartition(
                        context,
                        ResolveConfig(context),
                        context.RequestServices.GetRequiredService<IOrderTokenPartitionValidator>()));

            options.AddPolicy(RateLimitPolicies.Antiforgery, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "Antiforgery", 60, 60));

            options.AddPolicy(RateLimitPolicies.PublicRead, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "PublicRead", 100, 60));

            options.AddPolicy(RateLimitPolicies.AuthenticatedApi, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "AuthenticatedApi", 100, 15));

            options.AddPolicy(RateLimitPolicies.Webhook, context =>
                CreateSlidingWindowPartition(context, ResolveConfig(context), "Webhook", 100, 60));

            options.AddPolicy(RateLimitPolicies.GuestDataRights, context =>
                CreateFixedWindowPartition(context, ResolveConfig(context), "GuestDataRights", 5, 15));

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


    private static string ResolveClientIp(HttpContext context) =>
        context.RequestServices.GetRequiredService<IRateLimitPartitionKeyResolver>().Resolve(context);
}

public sealed class StorefrontPaymentPreferenceLimiterStore
{
    internal const int PruneMinIntervalMilliseconds = 1_000;

    private readonly TimeProvider _timeProvider;

    private readonly long _gateStartTimestamp;

    private long _lastPruneMilliseconds;

    public StorefrontPaymentPreferenceLimiterStore(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        _gateStartTimestamp = timeProvider.GetTimestamp();
    }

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
        var ipWindowSeconds = ipSection.GetValue("WindowSeconds", 0);
        var ipWindow = ipWindowSeconds > 0
            ? TimeSpan.FromSeconds(ipWindowSeconds)
            : TimeSpan.FromMinutes(ipSection.GetValue("WindowMinutes", 15));

        var ip = context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        var headerToken = context.Request.Headers["X-Order-Token"].FirstOrDefault();
        var validatedToken = validator.TryGetValidatedOrderToken(context, headerToken);

        var key = validatedToken is null ? $"ip:{ip}" : $"ip:{ip}|token:{validatedToken}";

        return RateLimitPartition.Get(key, _ =>
        {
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

                return new NonOwningChainedRateLimiter(ipLimiter, tokenLimiter);
            });

            PruneIdleLimiters(ipWindow, tokenWindow, GateMilliseconds());

            return limiter;
        });
    }

    private long GateMilliseconds() => (long)_timeProvider.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;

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
            if (limiter.IdleDuration is { } idle && idle > idleThreshold)
            {
                limiters.TryRemove(KeyValuePair.Create(key, limiter));
            }
        }
    }
}

public interface IOrderTokenPartitionValidator
{
    string? TryGetValidatedOrderToken(HttpContext context, string? headerToken);
}

public sealed class OrderTokenPartitionValidator(IMemoryCache cache) : IOrderTokenPartitionValidator
{
    private static readonly TimeSpan PositiveCacheDuration = TimeSpan.FromMinutes(5);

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
