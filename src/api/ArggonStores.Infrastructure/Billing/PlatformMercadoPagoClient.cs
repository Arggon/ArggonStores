using ArggonStores.Application.Billing;
using MercadoPago.Client;
using MercadoPago.Client.AuthorizedPayment;
using MercadoPago.Client.Preapproval;
using MercadoPago.Error;
using MercadoPago.Resource.PreApproval;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing;

/// <summary>
/// Live platform MP HTTP client (SDK). Gated by <c>Billing:SubscriptionsEnabled</c> at the
/// command/controller layer; this type still requires a non-empty AccessToken to call MP.
/// Tests substitute <c>FakePlatformMercadoPagoClient</c> — no live calls in CI.
/// </summary>
public sealed class PlatformMercadoPagoClient : IPlatformMercadoPagoClient
{
    private readonly PlatformMercadoPagoOptions _options;
    private readonly PreapprovalClient _preapprovalClient;
    private readonly AuthorizedPaymentClient _authorizedPaymentClient;
    private readonly ILogger<PlatformMercadoPagoClient> _logger;

    public PlatformMercadoPagoClient(
        IOptions<PlatformMercadoPagoOptions> options,
        PreapprovalClient preapprovalClient,
        AuthorizedPaymentClient authorizedPaymentClient,
        ILogger<PlatformMercadoPagoClient> logger)
    {
        _options = options.Value;
        _preapprovalClient = preapprovalClient;
        _authorizedPaymentClient = authorizedPaymentClient;
        _logger = logger;
    }

    public async Task<PlatformPreapprovalCreateResult> CreatePreapprovalAsync(
        PlatformPreapprovalCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.Currency, "ARS", StringComparison.Ordinal))
            throw new ArgumentException("Platform MP preapproval currency must be ARS.", nameof(request));
        if (request.AmountArs <= 0)
            throw new ArgumentException("Platform MP preapproval amount must be positive.", nameof(request));

        var token = RequireAccessToken();
        var createRequest = new PreapprovalCreateRequest
        {
            ExternalReference = request.ExternalReference,
            Reason = request.Reason,
            PayerEmail = string.IsNullOrWhiteSpace(request.PayerEmail) ? null : request.PayerEmail.Trim(),
            BackUrl = string.IsNullOrWhiteSpace(request.BackUrl) ? null : request.BackUrl.Trim(),
            // pending → hosted checkout; owner authorizes on MP's page (ADR-0011).
            Status = "pending",
            AutoRecurring = new PreApprovalAutoRecurringCreateRequest
            {
                CurrencyId = "ARS",
                TransactionAmount = request.AmountArs,
                Frequency = 1,
                FrequencyType = "months",
            },
        };

        try
        {
            var created = await _preapprovalClient.CreateAsync(
                createRequest,
                new RequestOptions { AccessToken = token },
                cancellationToken);

            var id = created.Id ?? throw new InvalidOperationException("Mercado Pago preapproval create returned no id.");
            var initPoint = ResolveInitPoint(created);
            return new PlatformPreapprovalCreateResult(
                PreapprovalId: id,
                InitPoint: initPoint ?? "",
                Status: created.Status ?? "pending",
                ExternalReference: created.ExternalReference ?? request.ExternalReference);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(
                ex,
                "Platform MP preapproval create failed (status {StatusCode}, external_reference present={HasRef})",
                ex.StatusCode,
                !string.IsNullOrEmpty(request.ExternalReference));
            throw;
        }
    }

    public async Task<PlatformPreapprovalSnapshot?> GetPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(preapprovalId))
            return null;

        var token = RequireAccessToken();
        try
        {
            var snap = await _preapprovalClient.GetAsync(
                preapprovalId.Trim(),
                new RequestOptions { AccessToken = token },
                cancellationToken);
            if (snap is null || string.IsNullOrEmpty(snap.Id))
                return null;

            return new PlatformPreapprovalSnapshot
            {
                Id = snap.Id,
                Status = snap.Status ?? "",
                ExternalReference = snap.ExternalReference ?? "",
                AutoRecurringAmount = snap.AutoRecurring?.TransactionAmount ?? 0m,
                CurrencyId = snap.AutoRecurring?.CurrencyId ?? "ARS",
                InitPoint = ResolveInitPoint(snap),
            };
        }
        catch (MercadoPagoApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public async Task<PlatformPaymentSnapshot?> GetAuthorizedPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(paymentId))
            return null;
        if (!long.TryParse(paymentId.Trim(), out var id))
        {
            _logger.LogWarning("Platform MP authorized_payment id is not numeric (len={Len})", paymentId.Trim().Length);
            return null;
        }

        var token = RequireAccessToken();
        try
        {
            var snap = await _authorizedPaymentClient.GetAsync(
                id,
                new RequestOptions { AccessToken = token },
                cancellationToken);
            if (snap is null || snap.Id is null)
                return null;

            return new PlatformPaymentSnapshot
            {
                Id = snap.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Status = snap.Status ?? "",
                PreapprovalId = snap.PreapprovalId ?? "",
                ExternalReference = snap.ExternalReference ?? "",
                TransactionAmount = snap.TransactionAmount,
                CurrencyId = snap.CurrencyId ?? "ARS",
                StatusDetail = snap.Payment?.StatusDetail,
            };
        }
        catch (MercadoPagoApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    private string RequireAccessToken()
    {
        if (string.IsNullOrWhiteSpace(_options.AccessToken))
        {
            throw new InvalidOperationException(
                "PlatformMercadoPago:AccessToken is not configured. Set AppHost user-secret " +
                "Parameters:mercadopago-platform-access-token or env MERCADOPAGO_PLATFORM_ACCESS_TOKEN " +
                "(ADO group arggonstores-prod). Never commit the value.");
        }

        return _options.AccessToken.Trim();
    }

    private string? ResolveInitPoint(Preapproval resource)
    {
        if (_options.UseSandbox && !string.IsNullOrWhiteSpace(resource.SandboxInitPoint))
            return resource.SandboxInitPoint;
        if (!string.IsNullOrWhiteSpace(resource.InitPoint))
            return resource.InitPoint;
        return resource.SandboxInitPoint;
    }
}
