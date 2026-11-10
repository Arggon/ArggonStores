using ArggonStores.Application.Billing;
using MercadoPago.Client;
using MercadoPago.Client.AuthorizedPayment;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preapproval;
using MercadoPago.Error;
using MercadoPago.Resource;
using MercadoPago.Resource.Payment;
using MercadoPago.Http;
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
    // Security P3: SDK DefaultHttpClient.DefaultHttpTimeout is 30s (read-only). Documented here
    // so a future SDK bump that changes the default is noticed in review.
    private static readonly TimeSpan ExpectedSdkHttpTimeout = TimeSpan.FromSeconds(30);

    private readonly PlatformMercadoPagoOptions _options;
    private readonly PreapprovalClient _preapprovalClient;
    private readonly AuthorizedPaymentClient _authorizedPaymentClient;
    private readonly PaymentClient _paymentClient;
    private readonly ILogger<PlatformMercadoPagoClient> _logger;
    private readonly Func<PreapprovalCreateRequest, RequestOptions, CancellationToken, Task<Preapproval>> _createPreapproval;

    public PlatformMercadoPagoClient(
        IOptions<PlatformMercadoPagoOptions> options,
        PreapprovalClient preapprovalClient,
        AuthorizedPaymentClient authorizedPaymentClient,
        PaymentClient paymentClient,
        ILogger<PlatformMercadoPagoClient> logger)
        : this(
            options,
            preapprovalClient,
            authorizedPaymentClient,
            paymentClient,
            logger,
            createPreapproval: null)
    {
    }

    /// <summary>
    /// Test seam (Architect M1): inject a create delegate to assert
    /// <c>X-Idempotency-Key</c> on <see cref="RequestOptions.CustomHeaders"/> without hitting MP.
    /// </summary>
    internal PlatformMercadoPagoClient(
        IOptions<PlatformMercadoPagoOptions> options,
        PreapprovalClient preapprovalClient,
        AuthorizedPaymentClient authorizedPaymentClient,
        PaymentClient paymentClient,
        ILogger<PlatformMercadoPagoClient> logger,
        Func<PreapprovalCreateRequest, RequestOptions, CancellationToken, Task<Preapproval>>? createPreapproval)
    {
        _options = options.Value;
        _preapprovalClient = preapprovalClient;
        _authorizedPaymentClient = authorizedPaymentClient;
        _paymentClient = paymentClient;
        _logger = logger;
        _createPreapproval = createPreapproval
            ?? ((req, opts, ct) => _preapprovalClient.CreateAsync(req, opts, ct));
        if (DefaultHttpClient.DefaultHttpTimeout != ExpectedSdkHttpTimeout)
        {
            _logger.LogWarning(
                "MercadoPago DefaultHttpClient.DefaultHttpTimeout is {Actual}; expected {Expected}. Review SDK upgrade.",
                DefaultHttpClient.DefaultHttpTimeout,
                ExpectedSdkHttpTimeout);
        }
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
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            throw new ArgumentException("Platform MP preapproval IdempotencyKey is required.", nameof(request));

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

        // Architect M1 / Reviewer M1 / Security P2-3: stable X-Idempotency-Key so retries collapse at MP.
        var requestOptions = BuildCreateRequestOptions(token, request.IdempotencyKey);

        try
        {
            var created = await _createPreapproval(createRequest, requestOptions, cancellationToken);

            var id = created.Id ?? throw new InvalidOperationException("Mercado Pago preapproval create returned no id.");
            var initPoint = ResolveInitPoint(created);
            return new PlatformPreapprovalCreateResult(
                PreapprovalId: id,
                InitPoint: initPoint ?? "",
                Status: created.Status ?? "pending",
                ExternalReference: created.ExternalReference ?? request.ExternalReference);
        }
        catch (MercadoPagoApiException ex) when (IsRateLimited(ex))
        {
            LogCreateFailure(ex, request, includeException: false);
            throw ToRateLimited(ex);
        }
        catch (MercadoPagoApiException ex) when (IsServerError(ex))
        {
            LogCreateFailure(ex, request, includeException: false);
            throw ToServerError(ex);
        }
        catch (MercadoPagoApiException ex)
        {
            // Security P3: never log raw ApiError / response body — status + presence flags only.
            LogCreateFailure(ex, request, includeException: false);
            throw new PlatformMercadoPagoRequestException(
                "Mercado Pago rejected the preapproval create.",
                StatusOf(ex));
        }
        catch (Exception ex)
        {
            if (!TryMapTransport(ex, cancellationToken, out var fault))
                throw;
            var timedOut = fault!.InnerException is OperationCanceledException;
            _logger.LogWarning(
                timedOut
                    ? "Platform MP preapproval create timed out (hasExternalReference={HasRef})"
                    : "Platform MP preapproval create transport fault (hasExternalReference={HasRef})",
                !string.IsNullOrEmpty(request.ExternalReference));
            throw fault;
        }
    }

    /// <summary>
    /// Builds SDK <see cref="RequestOptions"/> for preapproval create, including the
    /// stable <c>X-Idempotency-Key</c> header (Architect M1).
    /// </summary>
    internal static RequestOptions BuildCreateRequestOptions(string accessToken, string idempotencyKey)
    {
        var requestOptions = new RequestOptions { AccessToken = accessToken };
        requestOptions.CustomHeaders[Headers.IDEMPOTENCY_KEY] = idempotencyKey.Trim();
        return requestOptions;
    }

    public async Task<PlatformPreapprovalGetResult> GetPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(preapprovalId))
            return PlatformPreapprovalGetResult.Invalid.Instance;

        var token = RequireAccessToken();
        try
        {
            Preapproval? snap;
            try
            {
                snap = await _preapprovalClient.GetAsync(
                    preapprovalId.Trim(),
                    new RequestOptions { AccessToken = token },
                    cancellationToken);
            }
            catch (NullReferenceException)
            {
                // mercadopago-sdk 2.11.0 ParseResponse: a 200 JSON-null body
                // deserializes to a null Preapproval, then setting ApiResponse NREs.
                snap = null;
            }
            catch (Exception ex)
            {
                if (!TryMapTransport(ex, cancellationToken, out var fault))
                    throw;
                _logger.LogWarning(
                    "Platform MP preapproval GET transport or timeout failure (idLen={IdLen})",
                    preapprovalId.Trim().Length);
                throw fault!;
            }

            // Security #1264 P2: null body / empty Id is NOT a 404 — callers must not finalize cancel.
            if (snap is null || string.IsNullOrEmpty(snap.Id))
            {
                _logger.LogWarning(
                    "Platform MP preapproval GET returned empty/malformed snapshot (idLen={IdLen}, hasBody={HasBody})",
                    preapprovalId.Trim().Length,
                    snap is not null);
                return PlatformPreapprovalGetResult.Invalid.Instance;
            }

            return new PlatformPreapprovalGetResult.Found(new PlatformPreapprovalSnapshot
            {
                Id = snap.Id,
                Status = snap.Status ?? "",
                ExternalReference = snap.ExternalReference ?? "",
                AutoRecurringAmount = snap.AutoRecurring?.TransactionAmount ?? 0m,
                CurrencyId = snap.AutoRecurring?.CurrencyId ?? "ARS",
                InitPoint = ResolveInitPoint(snap),
            });
        }
        catch (MercadoPagoApiException ex) when (StatusOf(ex) == 404)
        {
            return PlatformPreapprovalGetResult.NotFound.Instance;
        }
        catch (MercadoPagoApiException ex) when (IsRateLimited(ex))
        {
            _logger.LogWarning(
                "Platform MP preapproval GET rate-limited (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                preapprovalId.Trim().Length);
            throw ToRateLimited(ex);
        }
        catch (MercadoPagoApiException ex) when (IsServerError(ex))
        {
            _logger.LogWarning(
                "Platform MP preapproval GET upstream fault (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                preapprovalId.Trim().Length);
            throw ToServerError(ex);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogWarning(
                "Platform MP preapproval GET rejected (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                preapprovalId.Trim().Length);
            throw new PlatformMercadoPagoRequestException(
                "Mercado Pago rejected the preapproval get.",
                StatusOf(ex));
        }
    }


    public async Task<PlatformPreapprovalSnapshot> UpdatePreapprovalAmountAsync(
        string preapprovalId,
        decimal amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(preapprovalId))
            throw new ArgumentException("Preapproval id is required.", nameof(preapprovalId));
        if (amountArs <= 0)
            throw new ArgumentException("Platform MP preapproval amount must be positive.", nameof(amountArs));
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency key is required for amount PUT.", nameof(idempotencyKey));

        var id = preapprovalId.Trim();
        var token = RequireAccessToken();
        // Design-972 §2.6 / Slice 5: PUT auto_recurring.transaction_amount from server plan only.
        // SDK UpdateRequest AutoRecurring exposes TransactionAmount (CurrencyId is create-only).
        var update = new PreapprovalUpdateRequest
        {
            AutoRecurring = new PreApprovalAutoRecurringUpdateRequest
            {
                TransactionAmount = amountArs,
            },
        };
        // Architect M1: stable X-Idempotency-Key per intended amount.
        var opts = BuildCreateRequestOptions(token, idempotencyKey);

        try
        {
            var updated = await _preapprovalClient.UpdateAsync(id, update, opts, cancellationToken);
            return new PlatformPreapprovalSnapshot
            {
                Id = updated.Id ?? id,
                Status = updated.Status ?? "",
                ExternalReference = updated.ExternalReference ?? "",
                AutoRecurringAmount = updated.AutoRecurring?.TransactionAmount ?? amountArs,
                CurrencyId = updated.AutoRecurring?.CurrencyId ?? "ARS",
                InitPoint = ResolveInitPoint(updated),
            };
        }
        catch (MercadoPagoApiException ex) when (IsRateLimited(ex))
        {
            _logger.LogWarning(
                "Platform MP preapproval amount update rate-limited (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                id.Length);
            throw ToRateLimited(ex);
        }
        catch (MercadoPagoApiException ex) when (IsServerError(ex))
        {
            _logger.LogWarning(
                "Platform MP preapproval amount update upstream fault (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                id.Length);
            throw ToServerError(ex);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogWarning(
                "Platform MP preapproval amount update rejected (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                id.Length);
            throw new PlatformMercadoPagoRequestException(
                "Mercado Pago rejected the preapproval amount update.",
                StatusOf(ex));
        }
        catch (Exception ex)
        {
            if (!TryMapTransport(ex, cancellationToken, out var fault))
                throw;
            var timedOut = fault!.InnerException is OperationCanceledException;
            _logger.LogWarning(
                timedOut
                    ? "Platform MP preapproval amount update timed out (idLen={IdLen})"
                    : "Platform MP preapproval amount update transport fault (idLen={IdLen})",
                id.Length);
            throw fault;
        }
    }

    public async Task<PlatformPreapprovalSnapshot> CancelPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(preapprovalId))
            throw new ArgumentException("Preapproval id is required.", nameof(preapprovalId));

        var id = preapprovalId.Trim();
        var token = RequireAccessToken();
        var update = new PreapprovalUpdateRequest { Status = "cancelled" };
        var opts = new RequestOptions { AccessToken = token };

        try
        {
            Preapproval? updated;
            try
            {
                updated = await _preapprovalClient.UpdateAsync(id, update, opts, cancellationToken);
            }
            catch (NullReferenceException)
            {
                // mercadopago-sdk 2.11.0 ParseResponse: a 200 JSON-null body NREs, same as GET.
                // Map to a retryable upstream fault (502 / mp_unavailable); never fake a cancel.
                updated = null;
            }

            if (updated is null || string.IsNullOrEmpty(updated.Id))
            {
                _logger.LogWarning(
                    "Platform MP preapproval cancel PUT returned empty/malformed snapshot (idLen={IdLen}, hasBody={HasBody})",
                    id.Length,
                    updated is not null);
                throw new PlatformMercadoPagoUpstreamException(
                    "Mercado Pago cancel returned an empty or malformed response.",
                    statusCode: null,
                    rateLimited: false);
            }

            return new PlatformPreapprovalSnapshot
            {
                Id = updated.Id,
                Status = updated.Status ?? "cancelled",
                ExternalReference = updated.ExternalReference ?? "",
                AutoRecurringAmount = updated.AutoRecurring?.TransactionAmount ?? 0m,
                CurrencyId = updated.AutoRecurring?.CurrencyId ?? "ARS",
                InitPoint = ResolveInitPoint(updated),
            };
        }
        catch (MercadoPagoApiException ex) when (IsRateLimited(ex))
        {
            _logger.LogWarning(
                "Platform MP preapproval cancel rate-limited (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                id.Length);
            throw ToRateLimited(ex);
        }
        catch (MercadoPagoApiException ex) when (IsServerError(ex))
        {
            _logger.LogWarning(
                "Platform MP preapproval cancel upstream fault (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                id.Length);
            throw ToServerError(ex);
        }
        catch (MercadoPagoApiException ex)
        {
            // Idempotent: already cancelled (or gone) — re-read and accept cancelled/404.
            if (StatusOf(ex) is 400 or 404)
            {
                var existing = await GetPreapprovalAsync(id, cancellationToken);
                // Only an explicit NotFound (404) is idempotent-cancelled. Invalid must not fake success.
                if (existing is PlatformPreapprovalGetResult.NotFound)
                {
                    return new PlatformPreapprovalSnapshot
                    {
                        Id = id,
                        Status = "cancelled",
                        ExternalReference = "",
                        AutoRecurringAmount = 0m,
                        CurrencyId = "ARS",
                    };
                }
                if (existing is PlatformPreapprovalGetResult.Found { Snapshot: var snap }
                    && string.Equals(snap.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
                    return snap;
            }

            _logger.LogWarning(
                "Platform MP preapproval cancel rejected (status {StatusCode}, idLen={IdLen})",
                StatusOf(ex),
                id.Length);
            throw new PlatformMercadoPagoRequestException(
                "Mercado Pago rejected the preapproval cancel.",
                StatusOf(ex));
        }
        catch (Exception ex)
        {
            if (!TryMapTransport(ex, cancellationToken, out var fault))
                throw;
            var timedOut = fault!.InnerException is OperationCanceledException;
            _logger.LogWarning(
                timedOut
                    ? "Platform MP preapproval cancel timed out (idLen={IdLen})"
                    : "Platform MP preapproval cancel transport fault (idLen={IdLen})",
                id.Length);
            throw fault;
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

            // Invoice-level status lives on the authorized_payment resource; nested
            // payment.status is separate (Architect PD2 matrix — no "declined").
            return new PlatformPaymentSnapshot
            {
                Id = snap.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                InvoiceStatus = snap.Status ?? "",
                Status = snap.Payment?.Status ?? "",
                PreapprovalId = snap.PreapprovalId ?? "",
                ExternalReference = snap.ExternalReference ?? "",
                TransactionAmount = snap.TransactionAmount,
                CurrencyId = snap.CurrencyId ?? "ARS",
                StatusDetail = snap.Payment?.StatusDetail,
                NestedPaymentId = snap.Payment?.Id?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
        }
        catch (MercadoPagoApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
        catch (Exception ex)
        {
            if (!TryMapTransport(ex, cancellationToken, out var fault))
                throw;
            var timedOut = fault!.InnerException is OperationCanceledException;
            _logger.LogWarning(
                timedOut
                    ? "Platform MP authorized_payment GET timed out (idLen={IdLen})"
                    : "Platform MP authorized_payment GET transport fault (idLen={IdLen})",
                paymentId.Trim().Length);
            throw fault;
        }
    }


    public async Task<PlatformRefundResult> RefundPaymentAsync(
        string providerPaymentId,
        decimal? amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(providerPaymentId))
            throw new ArgumentException("Provider payment id is required.", nameof(providerPaymentId));
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency key is required for refunds.", nameof(idempotencyKey));
        if (amountArs is <= 0)
            throw new ArgumentException("Refund amount must be positive when provided.", nameof(amountArs));

        // #1220 / Security P2: live refunds need an explicit second latch (or sandbox).
        if (!_options.UseSandbox && !_options.AllowLiveArrepentimientoRefunds)
        {
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Failed,
                ErrorCode = "live-refunds-disabled",
                RequestedAmountArs = amountArs,
            };
        }

        var token = RequireAccessToken();
        var chargeAmount = amountArs!.Value;
        long? paymentIdToRefund;
        ExistingRefundSum existing;
        try
        {
            paymentIdToRefund = await ResolveRefundablePaymentIdAsync(providerPaymentId.Trim(), cancellationToken)
                .ConfigureAwait(false);
            if (paymentIdToRefund is null)
            {
                return new PlatformRefundResult
                {
                    Outcome = PlatformRefundOutcome.Failed,
                    ErrorCode = "payment-not-found",
                    RequestedAmountArs = amountArs,
                };
            }

            existing = await SumExistingRefundsAsync(paymentIdToRefund.Value, token, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PlatformMercadoPagoUpstreamException ex)
        {
            var timedOut = ex.InnerException is OperationCanceledException;
            _logger.LogWarning(
                timedOut
                    ? "Platform MP refund lookup timed out (paymentIdLen={Len})"
                    : "Platform MP refund lookup transport fault (paymentIdLen={Len})",
                providerPaymentId.Trim().Length);
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Unknown,
                ErrorCode = UpstreamRefundErrorCode(ex),
                RequestedAmountArs = amountArs,
            };
        }

        // List-refunds API errors fail closed (do not prove a zero prior-refund total).
        if (existing.IsUnknown)
        {
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Unknown,
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = existing.UnknownErrorCode,
                RequestedAmountArs = amountArs,
            };
        }

        var classified = PlatformRefundAmountGuard.ClassifyExistingRefundTotal(
            chargeAmount, existing.ApprovedTotalArs, existing.InFlightTotalArs, existing.HasCountedRefunds);
        if (classified == PlatformRefundOutcome.Unknown)
        {
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Unknown,
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = existing.ApprovedTotalArs + existing.InFlightTotalArs <= 0m
                    ? "mp-list-refunds-malformed"
                    : PlatformRefundAmountGuard.InFlightUnknownErrorCode,
                RefundedTotalArs = existing.TotalArs,
                RequestedAmountArs = amountArs,
            };
        }

        if (classified == PlatformRefundOutcome.AlreadyRefunded)
        {
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.AlreadyRefunded,
                RefundId = existing.LatestRefundId ?? "existing-refund",
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                RefundedTotalArs = existing.TotalArs,
                RequestedAmountArs = chargeAmount,
            };
        }

        if (classified == PlatformRefundOutcome.Failed)
        {
            // Finance N3 / Legal: partial prior refund is not success.
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Failed,
                RefundId = existing.LatestRefundId,
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = "partial-prior-refund",
                RefundedTotalArs = existing.TotalArs,
                RequestedAmountArs = chargeAmount,
            };
        }

        // Finance N1: clamp to remaining refundable amount.
        var remaining = PlatformRefundAmountGuard.RemainingRefundableArs(chargeAmount, existing.TotalArs);
        if (remaining <= 0m)
        {
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.AlreadyRefunded,
                RefundId = existing.LatestRefundId ?? "existing-refund",
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                RefundedTotalArs = existing.TotalArs,
                RequestedAmountArs = chargeAmount,
            };
        }

        var opts = BuildCreateRequestOptions(token, idempotencyKey);
        try
        {
            var refund = await _paymentClient.RefundAsync(paymentIdToRefund.Value, remaining, opts, cancellationToken)
                .ConfigureAwait(false);

            var status = refund.Status ?? "";
            var refundId = refund.Id?.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (string.Equals(status, "approved", StringComparison.OrdinalIgnoreCase)
                || string.Equals(status, "authorized", StringComparison.OrdinalIgnoreCase))
            {
                return new PlatformRefundResult
                {
                    Outcome = PlatformRefundOutcome.Succeeded,
                    RefundId = refundId,
                    PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    RefundedTotalArs = existing.TotalArs + remaining,
                    RequestedAmountArs = remaining,
                };
            }

            // In-flight / ambiguous MP status — reconcile later; do not re-POST with a new key.
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Unknown,
                RefundId = refundId,
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = "refund-status-" + TruncateCode(status),
                RequestedAmountArs = remaining,
            };
        }
        catch (MercadoPagoApiException ex) when (IsRateLimited(ex) || IsServerError(ex))
        {
            _logger.LogWarning(
                "Platform MP refund upstream fault (status {StatusCode}, paymentIdLen={Len})",
                StatusOf(ex),
                providerPaymentId.Trim().Length);
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Unknown,
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = IsRateLimited(ex) ? "mp-rate-limited" : "mp-server-error",
                RequestedAmountArs = remaining,
            };
        }
        catch (MercadoPagoApiException ex)
        {
            var code = StatusOf(ex);
            // Idempotent already-refunded / conflict — only Succeeded when total covers the charge.
            if (code is 400 or 409)
            {
                ExistingRefundSum afterConflict;
                try
                {
                    afterConflict = await SumExistingRefundsAsync(paymentIdToRefund.Value, token, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (PlatformMercadoPagoUpstreamException transport)
                {
                    // Transport on the after-conflict re-read used to escape RefundPaymentAsync
                    // (sibling catch of the POST try cannot catch from this catch block).
                    var timedOut = transport.InnerException is OperationCanceledException;
                    _logger.LogWarning(
                        timedOut
                            ? "Platform MP refund conflict re-read timed out (paymentIdLen={Len})"
                            : "Platform MP refund conflict re-read transport fault (paymentIdLen={Len})",
                        providerPaymentId.Trim().Length);
                    return new PlatformRefundResult
                    {
                        Outcome = PlatformRefundOutcome.Unknown,
                        PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ErrorCode = timedOut ? "mp-timeout" : "mp-transport",
                        RequestedAmountArs = remaining,
                    };
                }

                if (afterConflict.IsUnknown)
                {
                    _logger.LogWarning(
                        "Platform MP refund conflict re-read failed closed (error {ErrorCode}, paymentIdLen={Len})",
                        afterConflict.UnknownErrorCode,
                        providerPaymentId.Trim().Length);
                    return new PlatformRefundResult
                    {
                        Outcome = PlatformRefundOutcome.Unknown,
                        PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ErrorCode = afterConflict.UnknownErrorCode,
                        RequestedAmountArs = remaining,
                    };
                }

                var afterClass = PlatformRefundAmountGuard.ClassifyExistingRefundTotal(
                    chargeAmount, afterConflict.ApprovedTotalArs, afterConflict.InFlightTotalArs, afterConflict.HasCountedRefunds);
                if (afterClass == PlatformRefundOutcome.Unknown)
                {
                    return new PlatformRefundResult
                    {
                        Outcome = PlatformRefundOutcome.Unknown,
                        PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ErrorCode = afterConflict.ApprovedTotalArs + afterConflict.InFlightTotalArs <= 0m
                            ? "mp-list-refunds-malformed"
                            : PlatformRefundAmountGuard.InFlightUnknownErrorCode,
                        RefundedTotalArs = afterConflict.TotalArs,
                        RequestedAmountArs = remaining,
                    };
                }

                if (afterClass == PlatformRefundOutcome.AlreadyRefunded)
                {
                    return new PlatformRefundResult
                    {
                        Outcome = PlatformRefundOutcome.AlreadyRefunded,
                        RefundId = afterConflict.LatestRefundId ?? "existing-refund",
                        PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        RefundedTotalArs = afterConflict.TotalArs,
                        RequestedAmountArs = chargeAmount,
                    };
                }

                if (afterClass == PlatformRefundOutcome.Failed)
                {
                    return new PlatformRefundResult
                    {
                        Outcome = PlatformRefundOutcome.Failed,
                        RefundId = afterConflict.LatestRefundId,
                        PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ErrorCode = "partial-prior-refund",
                        RefundedTotalArs = afterConflict.TotalArs,
                        RequestedAmountArs = chargeAmount,
                    };
                }
            }

            _logger.LogWarning(
                "Platform MP refund rejected (status {StatusCode}, paymentIdLen={Len})",
                code,
                providerPaymentId.Trim().Length);
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Failed,
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = "mp-reject-" + code,
                RequestedAmountArs = remaining,
            };
        }
        catch (Exception ex)
        {
            if (!TryMapTransport(ex, cancellationToken, out var fault))
                throw;
            var timedOut = fault!.InnerException is OperationCanceledException;
            _logger.LogWarning(
                timedOut
                    ? "Platform MP refund timed out (paymentIdLen={Len})"
                    : "Platform MP refund transport fault (paymentIdLen={Len})",
                providerPaymentId.Trim().Length);
            return new PlatformRefundResult
            {
                Outcome = PlatformRefundOutcome.Unknown,
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = timedOut ? "mp-timeout" : "mp-transport",
                RequestedAmountArs = remaining,
            };
        }
    }

    private async Task<long?> ResolveRefundablePaymentIdAsync(
        string providerPaymentId,
        CancellationToken cancellationToken)
    {
        // Prefer nested payment.id from authorized_payment when the ledger id is that resource.
        if (long.TryParse(providerPaymentId, out var authorizedId))
        {
            try
            {
                var snap = await _authorizedPaymentClient.GetAsync(
                    authorizedId,
                    new RequestOptions { AccessToken = RequireAccessToken() },
                    cancellationToken).ConfigureAwait(false);
                if (snap?.Payment?.Id is long nested)
                    return nested;
            }
            catch (MercadoPagoApiException ex)
            {
                // Fall through only on 404 — the ledger id may already be a payment id.
                // 5xx/429 (and other API errors) must not be treated as "use this id".
                if (StatusOf(ex) != 404)
                {
                    if (IsRateLimited(ex))
                        throw ToRateLimited(ex);
                    if (IsServerError(ex))
                        throw ToServerError(ex);
                    throw new PlatformMercadoPagoUpstreamException(
                        "MercadoPago authorized-payment lookup failed.",
                        StatusOf(ex),
                        rateLimited: false);
                }
            }
            catch (Exception ex)
            {
                if (!TryMapTransport(ex, cancellationToken, out var fault))
                    throw;
                throw fault!;
            }

            return authorizedId;
        }

        _logger.LogWarning("Platform MP refund providerPaymentId is not numeric (len={Len})", providerPaymentId.Length);
        return null;
    }

    private readonly record struct ExistingRefundSum(
        decimal TotalArs,
        string? LatestRefundId,
        string? UnknownErrorCode = null,
        bool HasCountedRefunds = false,
        decimal ApprovedTotalArs = 0m,
        decimal InFlightTotalArs = 0m)
    {
        public bool IsUnknown => UnknownErrorCode is not null;

        public static ExistingRefundSum Unknown(string errorCode) =>
            new(TotalArs: 0m, LatestRefundId: null, UnknownErrorCode: errorCode);
    }

    private async Task<ExistingRefundSum> SumExistingRefundsAsync(
        long paymentId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        try
        {
            ResourcesList<PaymentRefund>? list;
            try
            {
                list = await _paymentClient.ListRefundsAsync(
                    paymentId,
                    new RequestOptions { AccessToken = accessToken },
                    cancellationToken).ConfigureAwait(false);
            }
            catch (NullReferenceException)
            {
                // mercadopago-sdk 2.11.0 ParseResponse: a 200 JSON-null body
                // deserializes to a null list, then setting ApiResponse NREs (same as GET).
                _logger.LogWarning(
                    "Platform MP list-refunds returned a malformed null body (paymentIdLen={Len})",
                    paymentId.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
                return ExistingRefundSum.Unknown("mp-list-refunds-malformed");
            }

            // An empty 200 body deserializes to null and is not proof of zero (unlike a 200 `[]`).
            if (list is null)
            {
                _logger.LogWarning(
                    "Platform MP list-refunds returned an empty body (paymentIdLen={Len})",
                    paymentId.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
                return ExistingRefundSum.Unknown("mp-list-refunds-empty-body");
            }

            decimal approved = 0m;
            decimal inFlight = 0m;
            string? latestId = null;
            DateTime? latestDate = null;
            long? latestNumericId = null;
            var anyCounted = false;
            foreach (var r in list)
            {
                if (r.Amount is not { } amt || amt <= 0m)
                {
                    // A missing or non-positive amount would under-count the prior-refund total.
                    _logger.LogWarning(
                        "Platform MP list-refunds item missing or non-positive amount (paymentIdLen={Len})",
                        paymentId.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
                    return ExistingRefundSum.Unknown("mp-list-refunds-malformed");
                }

                if (!TryClassifyRefundStatus(r.Status, out var kind))
                {
                    _logger.LogError(
                        "Platform MP list-refunds item has an unknown or missing status (paymentIdLen={Len})",
                        paymentId.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
                    return ExistingRefundSum.Unknown("mp-list-refunds-unknown-status");
                }

                if (kind is RefundStatusClass.Approved or RefundStatusClass.InFlight)
                {
                    anyCounted = true;
                    if (kind == RefundStatusClass.Approved)
                    {
                        approved += amt;
                        ConsiderLatestRefund(r, ref latestId, ref latestDate, ref latestNumericId);
                    }
                    else
                    {
                        inFlight += amt;
                    }
                }
            }

            return anyCounted
                ? new ExistingRefundSum(
                    approved + inFlight,
                    latestId,
                    HasCountedRefunds: true,
                    ApprovedTotalArs: approved,
                    InFlightTotalArs: inFlight)
                : default;
        }
        catch (MercadoPagoApiException ex)
        {
            // Fail closed: a list-refunds API error does not prove a zero prior-refund total.
            // Any status that does not prove "no refunds" must not proceed to a refund POST.
            var errorCode = ListRefundsUnknownErrorCode(ex);
            _logger.LogWarning(
                "Platform MP list-refunds failed closed (status {StatusCode}, paymentIdLen={Len})",
                StatusOf(ex),
                paymentId.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
            return ExistingRefundSum.Unknown(errorCode);
        }
        catch (Exception ex)
        {
            if (!TryMapTransport(ex, cancellationToken, out var fault))
                throw;
            throw fault!;
        }
    }

    private static string TruncateCode(string value)
    {
        var t = value.Trim();
        return t.Length <= 32 ? t : t[..32];
    }

    private void LogCreateFailure(
        MercadoPagoApiException ex,
        PlatformPreapprovalCreateRequest request,
        bool includeException)
    {
        // Do not pass ex as the exception argument — Message/ApiError may contain payload fragments.
        if (includeException)
        {
            _logger.LogError(
                ex,
                "Platform MP preapproval create failed (status {StatusCode}, hasExternalReference={HasRef})",
                StatusOf(ex),
                !string.IsNullOrEmpty(request.ExternalReference));
            return;
        }

        _logger.LogError(
            "Platform MP preapproval create failed (status {StatusCode}, hasExternalReference={HasRef})",
            StatusOf(ex),
            !string.IsNullOrEmpty(request.ExternalReference));
    }

    private string RequireAccessToken()
    {
        if (string.IsNullOrWhiteSpace(_options.AccessToken))
        {
            throw new InvalidOperationException(
                "PlatformMercadoPago:AccessToken is not configured. Set AppHost user-secret " +
                "Parameters:mercadopago-platform-access-token or env MERCADOPAGO_PLATFORM_ACCESS_TOKEN " +
                "(ADO group arggonstores-prod). Never commit the value. " +
                "Do not reuse MercadoPagoApplication:AccessToken (OAuth marketplace app token).");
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

    private enum RefundStatusClass
    {
        Approved,
        InFlight,
        Excluded,
    }

    /// <summary>
    /// Count approved and in-flight refunds (pending / in_process / authorized).
    /// Exclude rejected / cancelled. Any other or missing status is not classifiable.
    /// Comparison is trimmed and ordinal-ignore-case. AlreadyRefunded requires approved coverage;
    /// in-flight rows still reduce the remaining POST amount and can yield Unknown.
    /// </summary>
    /// <returns><see langword="true"/> when the status is a known countable or excludable value.</returns>
    private static bool TryClassifyRefundStatus(string? status, out RefundStatusClass kind)
    {
        kind = RefundStatusClass.Excluded;
        if (string.IsNullOrWhiteSpace(status))
            return false;

        var normalized = status.Trim();
        if (normalized.Equals("approved", StringComparison.OrdinalIgnoreCase))
        {
            kind = RefundStatusClass.Approved;
            return true;
        }

        if (normalized.Equals("pending", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("in_process", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("authorized", StringComparison.OrdinalIgnoreCase))
        {
            kind = RefundStatusClass.InFlight;
            return true;
        }

        if (normalized.Equals("rejected", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("cancelled", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("canceled", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static void ConsiderLatestRefund(
        PaymentRefund refund,
        ref string? latestId,
        ref DateTime? latestDate,
        ref long? latestNumericId)
    {
        var idStr = refund.Id?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (idStr is null)
            return;

        if (refund.DateCreated is { } created)
        {
            var better = latestDate is null
                || created > latestDate
                || (created == latestDate
                    && refund.Id is long tied
                    && (latestNumericId is null || tied > latestNumericId));
            if (!better)
                return;
            latestDate = created;
            latestNumericId = refund.Id;
            latestId = idStr;
            return;
        }

        // No date on this row: only used when no date-based pick exists; then max id wins.
        if (latestDate is not null)
            return;
        if (refund.Id is long numeric && (latestNumericId is null || numeric > latestNumericId))
        {
            latestNumericId = numeric;
            latestId = idStr;
        }
    }

    private static string UpstreamRefundErrorCode(PlatformMercadoPagoUpstreamException ex)
    {
        if (ex.InnerException is OperationCanceledException)
            return "mp-timeout";
        if (ex.RateLimited)
            return "mp-rate-limited";
        if (ex.StatusCode is >= 500 and <= 599)
            return "mp-server-error";
        if (ex.StatusCode is int code)
            return "mp-authorized-lookup-" + code;
        return "mp-transport";
    }

    private static string ListRefundsUnknownErrorCode(MercadoPagoApiException ex)
    {
        if (IsRateLimited(ex))
            return "mp-rate-limited";
        if (IsServerError(ex))
            return "mp-server-error";
        var status = StatusOf(ex);
        return status is int code ? "mp-list-refunds-" + code : "mp-list-refunds-error";
    }

    private static bool IsRateLimited(MercadoPagoApiException ex) => StatusOf(ex) == 429;

    private static bool IsServerError(MercadoPagoApiException ex)
    {
        var status = StatusOf(ex);
        return status is >= 500 and <= 599;
    }

    private static int? StatusOf(MercadoPagoApiException ex) =>
        ex.StatusCode ?? ex.ApiResponse?.StatusCode;

    private static PlatformMercadoPagoUpstreamException ToRateLimited(MercadoPagoApiException ex) =>
        new("MercadoPago rate limited the request.", StatusOf(ex), rateLimited: true);

    private static PlatformMercadoPagoUpstreamException ToServerError(MercadoPagoApiException ex) =>
        new("MercadoPago returned a server error.", StatusOf(ex), rateLimited: false);

    /// <summary>
    /// Transport / HttpClient timeout → upstream so callers retry. Caller cancellation
    /// must not be wrapped.
    /// </summary>
    private static PlatformMercadoPagoUpstreamException ToTransportFault(Exception ex) =>
        new("Mercado Pago transport or timeout failure.", statusCode: null, rateLimited: false, inner: ex);

    /// <summary>
    /// Maps SDK-wrapped (and raw) HTTP-layer exceptions to a retryable transport/timeout
    /// <see cref="PlatformMercadoPagoUpstreamException"/>, or propagates a caller cancel.
    /// mercadopago-sdk 2.11.0 <c>MercadoPagoClient.SendAsync</c> wraps every HTTP-layer
    /// exception as <see cref="MercadoPagoException"/> whose <see cref="Exception.InnerException"/>
    /// is the <see cref="HttpRequestException"/> or <see cref="TaskCanceledException"/>.
    /// Raw exceptions are accepted as belt-and-braces. Any other inner exception is not mapped
    /// (the caller rethrows the original unchanged).
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when <paramref name="fault"/> should be thrown as a
    /// retryable upstream transport/timeout fault.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The caller cancelled <paramref name="cancellationToken"/>. Never wrap this as a transport fault.
    /// </exception>
    internal static bool TryMapTransport(
        Exception ex,
        CancellationToken cancellationToken,
        out PlatformMercadoPagoUpstreamException? fault)
    {
        fault = null;
        var inner = ex is MercadoPagoException { InnerException: { } wrapped } ? wrapped : ex;

        if (inner is HttpRequestException http)
        {
            fault = ToTransportFault(http);
            return true;
        }

        if (inner is OperationCanceledException oce)
        {
            if (IsHttpClientTimeout(oce, cancellationToken))
            {
                fault = ToTransportFault(oce);
                return true;
            }

            throw new OperationCanceledException(ex.Message, ex, cancellationToken);
        }

        return false;
    }

    /// <summary>
    /// HttpClient / SDK timeout arrives as <see cref="OperationCanceledException"/>
    /// (typically <see cref="TaskCanceledException"/>) that is not a cancel of
    /// <paramref name="cancellationToken"/>. Uses <paramref name="ex"/> so a TCE
    /// tied to the caller's token is never classified as a timeout.
    /// </summary>
    private static bool IsHttpClientTimeout(OperationCanceledException ex, CancellationToken cancellationToken)
    {
        // Caller cancel always wins — a shutdown must not be recorded as exhausted.
        if (cancellationToken.IsCancellationRequested)
            return false;

        // Use ex: a cooperative cancel of the same caller token is not a timeout,
        // even if the token has not yet flipped (defensive). Default-token or
        // HttpClient-timeout-CTS exceptions are timeouts.
        var tiedToCaller = cancellationToken.CanBeCanceled
            && ex.CancellationToken == cancellationToken;
        return !tiedToCaller;
    }
}
