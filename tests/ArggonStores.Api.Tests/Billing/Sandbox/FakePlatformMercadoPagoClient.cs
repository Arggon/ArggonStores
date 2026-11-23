using ArggonStores.Application.Billing;

namespace ArggonStores.Tests.Billing.Sandbox;






public sealed class FakePlatformMercadoPagoClient : IPlatformMercadoPagoClient
{
    private readonly object _gate = new();
    private readonly Dictionary<string, PlatformRefundResult> _refundsByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PlatformPreapprovalSnapshot> _preapprovals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PlatformPaymentSnapshot> _payments = new(StringComparer.Ordinal);
    private int _nextPreapproval;
    private int _nextPayment;
    private readonly HashSet<string> _fetchedPayments = new(StringComparer.Ordinal);

    public int CreatePreapprovalCalls { get; private set; }
    public int GetPreapprovalCalls { get; private set; }
    public int GetAuthorizedPaymentCalls { get; private set; }
    public int UpdatePreapprovalAmountCalls { get; private set; }


    public int FailNextAmountUpdates { get; set; }


    public List<(string PreapprovalId, decimal AmountArs, string IdempotencyKey)> AmountUpdates { get; } = new();
    public List<string> AmountIdempotencyKeys { get; } = new();

    public Exception? NextAmountUpdateFault { get; set; }
    public int CancelPreapprovalCalls { get; private set; }
    public int RefundPaymentCalls { get; private set; }
    public List<(string ProviderPaymentId, decimal? AmountArs, string IdempotencyKey)> RefundCalls { get; } = new();
    public List<string> RefundIdempotencyKeys { get; } = new();

    public PlatformRefundOutcome NextRefundOutcome { get; set; } = PlatformRefundOutcome.Succeeded;

    public Dictionary<string, PlatformRefundOutcome> RefundOutcomeByPaymentId { get; } = new(StringComparer.Ordinal);
    public int FailNextRefunds { get; set; }
    public string? NextRefundId { get; set; }

    public string? NextRefundErrorCode { get; set; }

    public string? NextListUnknownErrorCode { get; set; }

    public Dictionary<string, decimal> PriorRefundedTotalByPaymentId { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, decimal> PriorInFlightTotalByPaymentId { get; } = new(StringComparer.Ordinal);

    public int RefundPostCalls { get; private set; }


    public Exception? CancelPreapprovalFault { get; set; }





    public PlatformPreapprovalGetResult? NextGetResult { get; set; }


    public Exception? NextGetFault { get; set; }


    public PlatformPreapprovalCreateRequest? LastCreateRequest { get; private set; }

    public IReadOnlyCollection<string> FetchedPaymentIds
    {
        get { lock (_gate) return _fetchedPayments.ToArray(); }
    }

    public Task<PlatformPreapprovalCreateResult> CreatePreapprovalAsync(
        PlatformPreapprovalCreateRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        if (request.Currency is not "ARS")
            throw new ArgumentException("Sandbox platform MP only accepts ARS.", nameof(request));

        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            throw new ArgumentException("IdempotencyKey is required (maps to X-Idempotency-Key).", nameof(request));

        lock (_gate)
        {
            CreatePreapprovalCalls++;
            LastCreateRequest = request;
            var id = $"preapproval-sandbox-{++_nextPreapproval}";
            var snap = new PlatformPreapprovalSnapshot
            {
                Id = id,
                Status = "pending",
                ExternalReference = request.ExternalReference,
                AutoRecurringAmount = request.AmountArs,
                CurrencyId = "ARS",
                InitPoint = $"https://sandbox.mercadopago.com/checkout/v1/redirect?preapproval_id={id}",
            };
            _preapprovals[id] = snap;
            return Task.FromResult(new PlatformPreapprovalCreateResult(
                PreapprovalId: id,
                InitPoint: snap.InitPoint!,
                Status: snap.Status,
                ExternalReference: snap.ExternalReference));
        }
    }

    public Task<PlatformPreapprovalGetResult> GetPreapprovalAsync(
        string preapprovalId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            GetPreapprovalCalls++;
            if (NextGetFault is { } fault)
            {
                NextGetFault = null;
                throw fault;
            }
            if (NextGetResult is { } forced)
            {
                NextGetResult = null;
                return Task.FromResult(forced);
            }
            if (!_preapprovals.TryGetValue(preapprovalId, out var snap))
                return Task.FromResult<PlatformPreapprovalGetResult>(PlatformPreapprovalGetResult.NotFound.Instance);

            if (string.IsNullOrEmpty(snap.Id))
                return Task.FromResult<PlatformPreapprovalGetResult>(PlatformPreapprovalGetResult.Invalid.Instance);
            return Task.FromResult<PlatformPreapprovalGetResult>(
                new PlatformPreapprovalGetResult.Found(ClonePreapproval(snap)));
        }
    }


    public Task<PlatformPreapprovalSnapshot> UpdatePreapprovalAmountAsync(
        string preapprovalId,
        decimal amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(preapprovalId))
            throw new ArgumentException("Preapproval id is required.", nameof(preapprovalId));
        if (amountArs <= 0)
            throw new ArgumentException("Amount must be positive.", nameof(amountArs));
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));

        lock (_gate)
        {
            if (NextAmountUpdateFault is { } typed)
            {
                NextAmountUpdateFault = null;
                UpdatePreapprovalAmountCalls++;
                AmountIdempotencyKeys.Add(idempotencyKey.Trim());
                throw typed;
            }
            if (FailNextAmountUpdates > 0)
            {
                FailNextAmountUpdates--;
                UpdatePreapprovalAmountCalls++;
                AmountIdempotencyKeys.Add(idempotencyKey.Trim());
                throw new PlatformMercadoPagoUpstreamException(
                    "Simulated MP amount update failure.",
                    statusCode: 503,
                    rateLimited: false);
            }
            UpdatePreapprovalAmountCalls++;
            AmountIdempotencyKeys.Add(idempotencyKey.Trim());
            AmountUpdates.Add((preapprovalId.Trim(), amountArs, idempotencyKey.Trim()));
            if (!_preapprovals.TryGetValue(preapprovalId.Trim(), out var snap))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            var updated = new PlatformPreapprovalSnapshot
            {
                Id = snap.Id,
                Status = snap.Status,
                ExternalReference = snap.ExternalReference,
                AutoRecurringAmount = amountArs,
                CurrencyId = "ARS",
                InitPoint = snap.InitPoint,
            };
            _preapprovals[snap.Id] = updated;
            return Task.FromResult(ClonePreapproval(updated));
        }
    }

    public Task<PlatformPaymentSnapshot?> GetAuthorizedPaymentAsync(
        string paymentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            GetAuthorizedPaymentCalls++;
            if (!_payments.TryGetValue(paymentId, out var snap))
                return Task.FromResult<PlatformPaymentSnapshot?>(null);
            _fetchedPayments.Add(paymentId);
            return Task.FromResult<PlatformPaymentSnapshot?>(ClonePayment(snap));
        }
    }


    public Task<PlatformPreapprovalSnapshot> CancelPreapprovalAsync(
        string preapprovalId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(preapprovalId))
            throw new ArgumentException("Preapproval id is required.", nameof(preapprovalId));

        lock (_gate)
        {
            CancelPreapprovalCalls++;
            if (CancelPreapprovalFault is { } fault)
            {
                CancelPreapprovalFault = null;
                throw fault;
            }
            if (!_preapprovals.TryGetValue(preapprovalId, out var snap))
            {

                return Task.FromResult(new PlatformPreapprovalSnapshot
                {
                    Id = preapprovalId,
                    Status = "cancelled",
                    ExternalReference = "",
                    AutoRecurringAmount = 0m,
                    CurrencyId = "ARS",
                });
            }
            snap.Status = "cancelled";
            return Task.FromResult(ClonePreapproval(snap));
        }
    }



    public Task<PlatformRefundResult> RefundPaymentAsync(
        string providerPaymentId,
        decimal? amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerPaymentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        lock (_gate)
        {
            RefundPaymentCalls++;
            RefundCalls.Add((providerPaymentId.Trim(), amountArs, idempotencyKey.Trim()));
            RefundIdempotencyKeys.Add(idempotencyKey.Trim());



            var key = idempotencyKey.Trim();
            if (_refundsByKey.TryGetValue(key, out var prior))
                return Task.FromResult(prior);

            var paymentId = providerPaymentId.Trim();
            var chargeAmount = amountArs ?? 0m;
            if (NextListUnknownErrorCode is { } listCode)
            {
                var code = listCode;
                NextListUnknownErrorCode = null;
                return Task.FromResult(new PlatformRefundResult
                {
                    Outcome = PlatformRefundOutcome.Unknown,
                    PaymentId = paymentId,
                    ErrorCode = code,
                    RequestedAmountArs = chargeAmount,
                });
            }

            PriorRefundedTotalByPaymentId.TryGetValue(paymentId, out var approved);
            PriorInFlightTotalByPaymentId.TryGetValue(paymentId, out var inFlight);
            var classified = PlatformRefundAmountGuard.ClassifyExistingRefundTotal(
                chargeAmount, approved, inFlight, hasCountedRefunds: approved > 0m || inFlight > 0m);
            if (classified == PlatformRefundOutcome.AlreadyRefunded)
            {
                var already = new PlatformRefundResult
                {
                    Outcome = PlatformRefundOutcome.AlreadyRefunded,
                    RefundId = NextRefundId ?? $"ref-prior-{RefundPaymentCalls}",
                    PaymentId = paymentId,
                    RefundedTotalArs = approved + inFlight,
                    RequestedAmountArs = chargeAmount,
                };
                _refundsByKey[key] = already;
                return Task.FromResult(already);
            }

            if (classified == PlatformRefundOutcome.Unknown)
            {
                return Task.FromResult(new PlatformRefundResult
                {
                    Outcome = PlatformRefundOutcome.Unknown,
                    PaymentId = paymentId,
                    ErrorCode = approved + inFlight <= 0m
                        ? "mp-list-refunds-malformed"
                        : PlatformRefundAmountGuard.InFlightUnknownErrorCode,
                    RefundedTotalArs = approved + inFlight,
                    RequestedAmountArs = chargeAmount,
                });
            }

            PlatformRefundOutcome outcome;
            if (FailNextRefunds > 0)
            {
                FailNextRefunds--;
                outcome = NextRefundOutcome == PlatformRefundOutcome.Succeeded
                    ? PlatformRefundOutcome.Unknown
                    : NextRefundOutcome;
            }
            else if (RefundOutcomeByPaymentId.TryGetValue(paymentId, out var byPayment))
            {
                outcome = byPayment;
            }
            else
            {
                outcome = NextRefundOutcome;
            }

            var remaining = PlatformRefundAmountGuard.RemainingRefundableArs(chargeAmount, approved);
            if (remaining <= 0m)
            {
                return Task.FromResult(new PlatformRefundResult
                {
                    Outcome = PlatformRefundAmountGuard.ClassifyNonPositiveRemaining(),
                    PaymentId = paymentId,
                    ErrorCode = PlatformRefundAmountGuard.NonPositiveRemainingErrorCode,
                    RefundedTotalArs = approved + inFlight,
                    RequestedAmountArs = chargeAmount,
                });
            }

            RefundPostCalls++;
            var result = new PlatformRefundResult
            {
                Outcome = outcome,
                RefundId = outcome is PlatformRefundOutcome.Succeeded or PlatformRefundOutcome.AlreadyRefunded
                    ? (NextRefundId ?? $"ref-sandbox-{RefundPaymentCalls}")
                    : null,
                PaymentId = paymentId,
                ErrorCode = outcome is PlatformRefundOutcome.Failed or PlatformRefundOutcome.Unknown
                    ? (NextRefundErrorCode ?? ("fake-" + outcome.ToString().ToLowerInvariant()))
                    : null,
                RefundedTotalArs = outcome is PlatformRefundOutcome.Succeeded
                    ? approved + remaining
                    : approved + inFlight,
                RequestedAmountArs = remaining,
            };
            if (outcome == PlatformRefundOutcome.Succeeded)
                PriorRefundedTotalByPaymentId[paymentId] = approved + remaining;
            if (outcome is PlatformRefundOutcome.Succeeded or PlatformRefundOutcome.AlreadyRefunded)
                _refundsByKey[key] = result;
            return Task.FromResult(result);
        }
    }

    public PlatformPreapprovalSnapshot SeedPreapproval(
        string preapprovalId,
        string externalReference,
        string status = "authorized",
        decimal amountArs = 19999m)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(preapprovalId);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalReference);
        lock (_gate)
        {
            var snap = new PlatformPreapprovalSnapshot
            {
                Id = preapprovalId,
                Status = status,
                ExternalReference = externalReference,
                AutoRecurringAmount = amountArs,
                CurrencyId = "ARS",
                InitPoint = $"https://sandbox.mercadopago.com/checkout/v1/redirect?preapproval_id={preapprovalId}",
            };
            _preapprovals[preapprovalId] = snap;
            return ClonePreapproval(snap);
        }
    }


    public void RemovePreapproval(string preapprovalId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(preapprovalId);
        lock (_gate)
            _preapprovals.Remove(preapprovalId.Trim());
    }


    public void SetPreapprovalExternalReference(string preapprovalId, string externalReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(preapprovalId);
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId.Trim(), out var snap))
                throw new InvalidOperationException("Preapproval not seeded.");
            _preapprovals[preapprovalId.Trim()] = new PlatformPreapprovalSnapshot
            {
                Id = snap.Id,
                Status = snap.Status,
                ExternalReference = externalReference,
                AutoRecurringAmount = snap.AutoRecurringAmount,
                CurrencyId = snap.CurrencyId,
                InitPoint = snap.InitPoint,
            };
        }
    }


    public void SetPreapprovalId(string lookupKey, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lookupKey);
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(lookupKey.Trim(), out var snap))
                throw new InvalidOperationException("Preapproval not seeded.");
            _preapprovals[lookupKey.Trim()] = new PlatformPreapprovalSnapshot
            {
                Id = id,
                Status = snap.Status,
                ExternalReference = snap.ExternalReference,
                AutoRecurringAmount = snap.AutoRecurringAmount,
                CurrencyId = snap.CurrencyId,
                InitPoint = snap.InitPoint,
            };
        }
    }

    public PlatformPreapprovalSnapshot AuthorizePreapproval(string preapprovalId)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var snap))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            snap.Status = "authorized";
            return ClonePreapproval(snap);
        }
    }

    public PlatformPreapprovalSnapshot CancelPreapproval(string preapprovalId)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var snap))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            snap.Status = "cancelled";
            return ClonePreapproval(snap);
        }
    }

    public PlatformPaymentSnapshot SeedApprovedPayment(
        string preapprovalId,
        decimal? amount = null,
        string? paymentId = null)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var pre))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            var id = paymentId ?? $"pay-sandbox-{++_nextPayment}";
            var snap = new PlatformPaymentSnapshot
            {
                Id = id,
                Status = "approved",
                InvoiceStatus = "processed",
                PreapprovalId = preapprovalId,
                ExternalReference = pre.ExternalReference,
                TransactionAmount = amount ?? pre.AutoRecurringAmount,
                CurrencyId = "ARS",
                StatusDetail = "accredited",
            };
            _payments[id] = snap;
            return ClonePayment(snap);
        }
    }

    public PlatformPaymentSnapshot SeedDeclinedPayment(
        string preapprovalId,
        string statusDetail = "cc_rejected_insufficient_amount",
        string? paymentId = null)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var pre))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            var id = paymentId ?? $"pay-sandbox-{++_nextPayment}";
            var snap = new PlatformPaymentSnapshot
            {
                Id = id,
                Status = "rejected",
                InvoiceStatus = "processed",
                PreapprovalId = preapprovalId,
                ExternalReference = pre.ExternalReference,
                TransactionAmount = pre.AutoRecurringAmount,
                CurrencyId = "ARS",
                StatusDetail = statusDetail,
            };
            _payments[id] = snap;
            return ClonePayment(snap);
        }
    }


    public PlatformPaymentSnapshot SeedRecyclingPayment(
        string preapprovalId,
        string? paymentId = null,
        string nestedPaymentStatus = "pending")
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var pre))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            var id = paymentId ?? $"pay-sandbox-{++_nextPayment}";
            var snap = new PlatformPaymentSnapshot
            {
                Id = id,
                Status = nestedPaymentStatus,
                InvoiceStatus = "recycling",
                PreapprovalId = preapprovalId,
                ExternalReference = pre.ExternalReference,
                TransactionAmount = pre.AutoRecurringAmount,
                CurrencyId = "ARS",
                StatusDetail = "pending_contingency",
            };
            _payments[id] = snap;
            return ClonePayment(snap);
        }
    }

    public PlatformPaymentSnapshot SeedScheduledPayment(
        string preapprovalId,
        string? paymentId = null)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var pre))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            var id = paymentId ?? $"pay-sandbox-{++_nextPayment}";
            var snap = new PlatformPaymentSnapshot
            {
                Id = id,
                Status = "pending",
                InvoiceStatus = "scheduled",
                PreapprovalId = preapprovalId,
                ExternalReference = pre.ExternalReference,
                TransactionAmount = pre.AutoRecurringAmount,
                CurrencyId = "ARS",
                StatusDetail = "pending",
            };
            _payments[id] = snap;
            return ClonePayment(snap);
        }
    }

    public IReadOnlyList<PlatformPaymentSnapshot> ListUnfetchedPayments(string preapprovalId)
    {
        lock (_gate)
        {
            return _payments.Values
                .Where(p => p.PreapprovalId == preapprovalId && !_fetchedPayments.Contains(p.Id))
                .Select(ClonePayment)
                .ToArray();
        }
    }

    private static PlatformPreapprovalSnapshot ClonePreapproval(PlatformPreapprovalSnapshot s) => new()
    {
        Id = s.Id,
        Status = s.Status,
        ExternalReference = s.ExternalReference,
        AutoRecurringAmount = s.AutoRecurringAmount,
        CurrencyId = s.CurrencyId,
        InitPoint = s.InitPoint,
    };

    private static PlatformPaymentSnapshot ClonePayment(PlatformPaymentSnapshot s) => new()
    {
        Id = s.Id,
        Status = s.Status,
        InvoiceStatus = s.InvoiceStatus,
        PreapprovalId = s.PreapprovalId,
        ExternalReference = s.ExternalReference,
        TransactionAmount = s.TransactionAmount,
        CurrencyId = s.CurrencyId,
        StatusDetail = s.StatusDetail,
    };
}
