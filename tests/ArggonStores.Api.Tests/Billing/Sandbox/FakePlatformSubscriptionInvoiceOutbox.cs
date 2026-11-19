using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>In-memory outbox fake over Pending → Issued/Failed hook transitions (#974).</summary>
public sealed class FakePlatformSubscriptionInvoiceOutbox : IPlatformSubscriptionInvoiceOutbox
{
    private readonly object _gate = new();
    private readonly List<HookRow> _hooks = new();

    private sealed class HookRow
    {
        public required PlatformSubscriptionInvoiceHookClaim Claim { get; set; }
        public string Status { get; set; } = "Pending";
        public Guid? FiscalDocumentId { get; set; }
        public string? LastErrorCode { get; set; }
        public bool Locked { get; set; }
        public int RenewCount { get; set; }
        public DateTime LeaseUntilUtc { get; set; }
    }

    public void Enqueue(PlatformSubscriptionInvoiceHookClaim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);
        PlatformFacturaCMoney.EnsureArsAmount(claim.AmountArs);
        lock (_gate)
        {
            if (_hooks.Any(h => h.Claim.AuthorizedPaymentId == claim.AuthorizedPaymentId))
                throw new InvalidOperationException("AuthorizedPaymentId already enqueued.");
            _hooks.Add(new HookRow { Claim = claim, LeaseUntilUtc = claim.LeaseUntilUtc });
        }
    }

    public IReadOnlyList<(Guid HookId, string Status, Guid? FiscalDocumentId, string? LastErrorCode)> Snapshot()
    {
        lock (_gate)
            return _hooks.Select(h => (h.Claim.HookId, h.Status, h.FiscalDocumentId, h.LastErrorCode)).ToArray();
    }

    public int RenewCountFor(Guid hookId)
    {
        lock (_gate)
            return _hooks.Single(h => h.Claim.HookId == hookId).RenewCount;
    }

    public Task<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>> ClaimPendingAsync(
        int maxCount, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (maxCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxCount));

        lock (_gate)
        {
            var claimed = new List<PlatformSubscriptionInvoiceHookClaim>();
            foreach (var row in _hooks)
            {
                if (claimed.Count >= maxCount) break;
                if (row.Status != "Pending" || row.Locked) continue;
                row.Locked = true;
                row.Claim = row.Claim with { LeaseUntilUtc = row.LeaseUntilUtc };
                claimed.Add(row.Claim);
            }
            return Task.FromResult<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>>(claimed);
        }
    }

    public Task<DateTime?> RenewLeaseAsync(
        Guid hookId,
        DateTime heldLeaseUntilUtc,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var row = _hooks.Single(h => h.Claim.HookId == hookId);
            // Mirror PG CAS: still Pending, still the lease this claim holds.
            if (row.Status != "Pending" || row.LeaseUntilUtc != heldLeaseUntilUtc)
                return Task.FromResult<DateTime?>(null);
            row.RenewCount++;
            // Never shorten: keep the held lease when the fake has no clock to extend with.
            return Task.FromResult<DateTime?>(row.LeaseUntilUtc);
        }
    }

    public Task MarkIssuedAsync(Guid hookId, Guid fiscalDocumentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var row = _hooks.Single(h => h.Claim.HookId == hookId);
            if (row.Status == "Issued")
                return Task.CompletedTask; // idempotent
            if (row.Status is not ("Pending" or "Failed"))
                throw new InvalidOperationException($"Hook {hookId} is already {row.Status}.");
            row.Status = "Issued";
            row.FiscalDocumentId = fiscalDocumentId;
            row.LastErrorCode = null;
            row.Locked = false;
            return Task.CompletedTask;
        }
    }

    public Task MarkFailedAsync(Guid hookId, string errorCode, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        lock (_gate)
        {
            var row = _hooks.Single(h => h.Claim.HookId == hookId);
            if (row.Status is "Issued" or "Failed")
                throw new InvalidOperationException($"Hook {hookId} is already {row.Status}.");
            row.Status = "Failed";
            row.LastErrorCode = errorCode.Trim();
            row.Locked = false;
            return Task.CompletedTask;
        }
    }

    public Task<bool> MarkNeedsReceptorAsync(
        Guid hookId,
        Guid storeId,
        string errorCode,
        DateTime renewedLeaseUntilUtc,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        lock (_gate)
        {
            var row = _hooks.Single(h => h.Claim.HookId == hookId);
            // Mirror the PG CAS: 0 rows / false leaves Issued, Failed, or already-NeedsReceptor
            // (and a mismatched lease or StoreId) unchanged.
            if (row.Status != "Pending"
                || row.Claim.StoreId != storeId
                || row.LeaseUntilUtc != renewedLeaseUntilUtc)
                return Task.FromResult(false);
            row.Status = "NeedsReceptor";
            row.LastErrorCode = errorCode.Trim();
            row.Locked = false;
            return Task.FromResult(true);
        }
    }

    public Task<IReadOnlyList<PlatformSubscriptionInvoiceSlaBreach>> ListPendingSlaBreachesAsync(
        TimeSpan sla,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Unit fake: SLA coverage is exercised in PostgreSql worker tests.
        return Task.FromResult<IReadOnlyList<PlatformSubscriptionInvoiceSlaBreach>>([]);
    }
}
