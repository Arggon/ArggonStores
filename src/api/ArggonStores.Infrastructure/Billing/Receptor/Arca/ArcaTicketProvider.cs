using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>A WSAA access ticket (Token/Sign) with the instant it stops being usable.</summary>
public sealed record ArcaAccessTicket(string Token, string Sign, DateTimeOffset ExpiresAt);

/// <summary>Supplies a valid WSAA access ticket, cached and refreshed with a preventive margin.</summary>
public interface IArcaTicketProvider
{
    Task<ArcaAccessTicket> GetTicketAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// In-memory, single-flight WSAA ticket cache (design-771 §3 minimal slice). One ticket serves the
/// process for the configured service; it is refreshed when less than
/// <see cref="ArcaReceptorOptions.TicketRefreshMarginMinutes"/> remain and capped by
/// <see cref="ArcaReceptorOptions.TicketMaxLifetimeMinutes"/>. A "ya posee un TA válido" answer
/// reuses an unexpired cached ticket instead of looping on <c>loginCms</c>. Token/Sign are never
/// logged.
/// </summary>
public sealed class ArcaTicketProvider : IArcaTicketProvider
{
    private readonly ArcaCmsSigner _signer;
    private readonly ArcaWsaaClient _wsaaClient;
    private readonly IOptionsMonitor<ArcaReceptorOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ArcaTicketProvider> _logger;

    private readonly object _gate = new();
    private readonly SemaphoreSlim _loginLock = new(1, 1);
    private ArcaAccessTicket? _cached;

    public ArcaTicketProvider(
        ArcaCmsSigner signer,
        ArcaWsaaClient wsaaClient,
        IOptionsMonitor<ArcaReceptorOptions> options,
        TimeProvider time,
        ILogger<ArcaTicketProvider> logger)
    {
        _signer = signer;
        _wsaaClient = wsaaClient;
        _options = options;
        _time = time;
        _logger = logger;
    }

    public async Task<ArcaAccessTicket> GetTicketAsync(CancellationToken cancellationToken = default)
    {
        var options = _options.CurrentValue;
        var now = _time.GetUtcNow();
        var margin = TimeSpan.FromMinutes(Math.Max(0, options.TicketRefreshMarginMinutes));

        lock (_gate)
        {
            if (IsUsable(_cached, now, margin))
                return _cached!;
        }

        await _loginLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            now = _time.GetUtcNow();
            lock (_gate)
            {
                // Another caller refreshed while we waited.
                if (IsUsable(_cached, now, margin))
                    return _cached!;
            }

            try
            {
                var uniqueId = ArcaTraBuilder.NewUniqueId(_time);
                var tra = ArcaTraBuilder.Build(_time.GetUtcNow(), options.ServiceName, uniqueId);
                var signedTra = _signer.Sign(tra, options.TicketSigningDigest);
                var login = await _wsaaClient.LoginAsync(signedTra, cancellationToken).ConfigureAwait(false);

                var maxLifetime = TimeSpan.FromMinutes(Math.Clamp(options.TicketMaxLifetimeMinutes, 1, 720));
                var expiresAt = login.ExpirationTime > now + maxLifetime ? now + maxLifetime : login.ExpirationTime;
                var ticket = new ArcaAccessTicket(login.Token, login.Sign, expiresAt);
                lock (_gate)
                {
                    _cached = ticket;
                }

                _logger.LogInformation(
                    "ARCA access ticket acquired for service {Service}; expires at {ExpiresAt:u}",
                    options.ServiceName,
                    expiresAt);
                return ticket;
            }
            catch (ArcaTicketAlreadyValidException ex)
            {
                lock (_gate)
                {
                    if (IsUsable(_cached, now, TimeSpan.Zero))
                    {
                        _logger.LogWarning(
                            "WSAA reports an already-valid ticket; reusing the cached one until it expires");
                        return _cached!;
                    }
                }

                throw new ArcaServiceException(
                    "WSAA reports an already-valid access ticket that this process does not hold; refusing to loop.",
                    ex);
            }
        }
        finally
        {
            _loginLock.Release();
        }
    }

    private static bool IsUsable(ArcaAccessTicket? ticket, DateTimeOffset now, TimeSpan margin) =>
        ticket is not null && ticket.ExpiresAt - margin > now;
}
