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






public sealed class PlatformMercadoPagoClient : IPlatformMercadoPagoClient
{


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

            Status = "pending",
            AutoRecurring = new PreApprovalAutoRecurringCreateRequest
            {
                CurrencyId = "ARS",
                TransactionAmount = request.AmountArs,
                Frequency = 1,
                FrequencyType = "months",
            },
        };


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


        var update = new PreapprovalUpdateRequest
        {
            AutoRecurring = new PreApprovalAutoRecurringUpdateRequest
            {
                TransactionAmount = amountArs,
            },
        };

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

            if (StatusOf(ex) is 400 or 404)
            {
                var existing = await GetPreapprovalAsync(id, cancellationToken);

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


        var remaining = PlatformRefundAmountGuard.RemainingRefundableArs(chargeAmount, existing.ApprovedTotalArs);
        if (remaining <= 0m)
        {


            return new PlatformRefundResult
            {
                Outcome = PlatformRefundAmountGuard.ClassifyNonPositiveRemaining(),
                PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ErrorCode = PlatformRefundAmountGuard.NonPositiveRemainingErrorCode,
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


            if (status.Trim().Equals("approved", StringComparison.OrdinalIgnoreCase))
            {
                return new PlatformRefundResult
                {
                    Outcome = PlatformRefundOutcome.Succeeded,
                    RefundId = refundId,
                    PaymentId = paymentIdToRefund.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    RefundedTotalArs = existing.ApprovedTotalArs + remaining,
                    RequestedAmountArs = remaining,
                };
            }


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


                _logger.LogWarning(
                    "Platform MP list-refunds returned a malformed null body (paymentIdLen={Len})",
                    paymentId.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
                return ExistingRefundSum.Unknown("mp-list-refunds-malformed");
            }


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





    private static PlatformMercadoPagoUpstreamException ToTransportFault(Exception ex) =>
        new("Mercado Pago transport or timeout failure.", statusCode: null, rateLimited: false, inner: ex);

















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







    private static bool IsHttpClientTimeout(OperationCanceledException ex, CancellationToken cancellationToken)
    {

        if (cancellationToken.IsCancellationRequested)
            return false;




        var tiedToCaller = cancellationToken.CanBeCanceled
            && ex.CancellationToken == cancellationToken;
        return !tiedToCaller;
    }
}
