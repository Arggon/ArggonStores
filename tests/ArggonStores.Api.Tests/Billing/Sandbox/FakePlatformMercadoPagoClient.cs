namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// Test-local mirror of design-973 Slice 3 <c>IPlatformMercadoPagoClient</c>.
/// Lives in the test project so #976b does not start Slice 3; when 3a lands,
/// Application owns the port and this type implements it (or moves beside it).
/// Never calls the network — free-tier / every-PR safe.
/// </summary>
public interface ISandboxPlatformMercadoPagoClient
{
    Task<SandboxPreapprovalSnapshot> CreatePreapprovalAsync(
        SandboxPreapprovalCreateRequest request, CancellationToken ct = default);

    Task<SandboxPreapprovalSnapshot?> GetPreapprovalAsync(
        string preapprovalId, CancellationToken ct = default);

    Task<SandboxAuthorizedPaymentSnapshot?> GetAuthorizedPaymentAsync(
        string paymentId, CancellationToken ct = default);
}

public sealed record SandboxPreapprovalCreateRequest(
    string ExternalReference,
    decimal AmountArs,
    string Currency,
    string? PayerEmail);

public sealed class SandboxPreapprovalSnapshot
{
    public required string Id { get; init; }
    public required string Status { get; set; }
    public required string ExternalReference { get; init; }
    public decimal AutoRecurringAmount { get; init; }
    public string CurrencyId { get; init; } = "ARS";
    public string? InitPoint { get; init; }
}

public sealed class SandboxAuthorizedPaymentSnapshot
{
    public required string Id { get; init; }
    public required string Status { get; set; }
    public required string PreapprovalId { get; init; }
    public required string ExternalReference { get; init; }
    public decimal TransactionAmount { get; init; }
    public string CurrencyId { get; init; } = "ARS";
    public string? StatusDetail { get; set; }
}

/// <summary>
/// In-process fake platform MP. Script approved / declined payments and
/// cancelled preapprovals; tracks fetch counts for idempotency / reconcile
/// assertions. No HTTP.
/// </summary>
public sealed class FakePlatformMercadoPagoClient : ISandboxPlatformMercadoPagoClient
{
    private readonly object _gate = new();
    private readonly Dictionary<string, SandboxPreapprovalSnapshot> _preapprovals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SandboxAuthorizedPaymentSnapshot> _payments = new(StringComparer.Ordinal);
    private int _nextPreapproval;
    private int _nextPayment;

    public int CreatePreapprovalCalls { get; private set; }
    public int GetPreapprovalCalls { get; private set; }
    public int GetAuthorizedPaymentCalls { get; private set; }

    /// <summary>Payment ids already returned by <see cref="GetAuthorizedPaymentAsync"/> (reconcile / duplicate checks).</summary>
    public IReadOnlyCollection<string> FetchedPaymentIds
    {
        get { lock (_gate) return _fetchedPayments.ToArray(); }
    }

    private readonly HashSet<string> _fetchedPayments = new(StringComparer.Ordinal);

    public Task<SandboxPreapprovalSnapshot> CreatePreapprovalAsync(
        SandboxPreapprovalCreateRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        if (request.Currency is not "ARS")
            throw new ArgumentException("Sandbox platform MP only accepts ARS.", nameof(request));

        lock (_gate)
        {
            CreatePreapprovalCalls++;
            var id = $"preapproval-sandbox-{++_nextPreapproval}";
            var snap = new SandboxPreapprovalSnapshot
            {
                Id = id,
                Status = "pending",
                ExternalReference = request.ExternalReference,
                AutoRecurringAmount = request.AmountArs,
                CurrencyId = "ARS",
                InitPoint = $"https://sandbox.local/mp/init/{id}",
            };
            _preapprovals[id] = snap;
            return Task.FromResult(snap);
        }
    }

    public Task<SandboxPreapprovalSnapshot?> GetPreapprovalAsync(
        string preapprovalId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
        {
            GetPreapprovalCalls++;
            return Task.FromResult(
                _preapprovals.TryGetValue(preapprovalId, out var snap) ? ClonePreapproval(snap) : null);
        }
    }

    public Task<SandboxAuthorizedPaymentSnapshot?> GetAuthorizedPaymentAsync(
        string paymentId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
        {
            GetAuthorizedPaymentCalls++;
            if (!_payments.TryGetValue(paymentId, out var snap))
                return Task.FromResult<SandboxAuthorizedPaymentSnapshot?>(null);
            _fetchedPayments.Add(paymentId);
            return Task.FromResult<SandboxAuthorizedPaymentSnapshot?>(ClonePayment(snap));
        }
    }

    /// <summary>Authorize a pending preapproval (card linked on MP hosted page).</summary>
    public SandboxPreapprovalSnapshot AuthorizePreapproval(string preapprovalId)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var snap))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            snap.Status = "authorized";
            return ClonePreapproval(snap);
        }
    }

    /// <summary>Cancel a preapproval (baja / MP-side cancel).</summary>
    public SandboxPreapprovalSnapshot CancelPreapproval(string preapprovalId)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var snap))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            snap.Status = "cancelled";
            return ClonePreapproval(snap);
        }
    }

    /// <summary>Seed an approved authorized_payment for a preapproval (first charge / renewal).</summary>
    public SandboxAuthorizedPaymentSnapshot SeedApprovedPayment(
        string preapprovalId,
        decimal? amount = null,
        string? paymentId = null)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var pre))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            var id = paymentId ?? $"pay-sandbox-{++_nextPayment}";
            var snap = new SandboxAuthorizedPaymentSnapshot
            {
                Id = id,
                Status = "approved",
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

    /// <summary>Seed a declined / rejected authorized_payment (PastDue entry).</summary>
    public SandboxAuthorizedPaymentSnapshot SeedDeclinedPayment(
        string preapprovalId,
        string statusDetail = "cc_rejected_insufficient_amount",
        string? paymentId = null)
    {
        lock (_gate)
        {
            if (!_preapprovals.TryGetValue(preapprovalId, out var pre))
                throw new InvalidOperationException($"Unknown preapproval '{preapprovalId}'.");
            var id = paymentId ?? $"pay-sandbox-{++_nextPayment}";
            var snap = new SandboxAuthorizedPaymentSnapshot
            {
                Id = id,
                Status = "rejected",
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

    /// <summary>
    /// Payments seeded for a preapproval that have never been fetched —
    /// the "missed webhook + reconcile" matrix row drives apply from these.
    /// </summary>
    public IReadOnlyList<SandboxAuthorizedPaymentSnapshot> ListUnfetchedPayments(string preapprovalId)
    {
        lock (_gate)
        {
            return _payments.Values
                .Where(p => p.PreapprovalId == preapprovalId && !_fetchedPayments.Contains(p.Id))
                .Select(ClonePayment)
                .ToArray();
        }
    }

    private static SandboxPreapprovalSnapshot ClonePreapproval(SandboxPreapprovalSnapshot s) => new()
    {
        Id = s.Id,
        Status = s.Status,
        ExternalReference = s.ExternalReference,
        AutoRecurringAmount = s.AutoRecurringAmount,
        CurrencyId = s.CurrencyId,
        InitPoint = s.InitPoint,
    };

    private static SandboxAuthorizedPaymentSnapshot ClonePayment(SandboxAuthorizedPaymentSnapshot s) => new()
    {
        Id = s.Id,
        Status = s.Status,
        PreapprovalId = s.PreapprovalId,
        ExternalReference = s.ExternalReference,
        TransactionAmount = s.TransactionAmount,
        CurrencyId = s.CurrencyId,
        StatusDetail = s.StatusDetail,
    };
}
