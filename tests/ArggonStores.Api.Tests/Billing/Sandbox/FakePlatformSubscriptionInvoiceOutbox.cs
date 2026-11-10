using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>In-memory outbox fake over Pending → Issued/Failed hook transitions (#974).</summary>
public sealed class FakePlatformSubscriptionInvoiceOutbox : IPlatformSubscriptionInvoiceOutbox
{
    private readonly object _gate = new();
    private readonly List<HookRow> _hooks = new();

    private sealed class HookRow
    {
        public required PlatformSubscriptionInvoiceHookClaim Claim { get; init; }
        public string Status { get; set; } = "Pending";
        public Guid? FiscalDocumentId { get; set; }
        public string? LastErrorCode { get; set; }
        public bool Locked { get; set; }
        public int RenewCount { get; set; }
    }

    public void Enqueue(PlatformSubscriptionInvoiceHookClaim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);
        PlatformFacturaCMoney.EnsureArsAmount(claim.AmountArs);
        lock (_gate)
        {
            if (_hooks.Any(h => h.Claim.AuthorizedPaymentId == claim.AuthorizedPaymentId))
                throw new InvalidOperationException("AuthorizedPaymentId already enqueued.");
            _hooks.Add(new HookRow { Claim = claim });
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
                claimed.Add(row.Claim);
            }
            return Task.FromResult<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>>(claimed);
        }
    }

    public Task<bool> RenewLeaseAsync(
        Guid hookId,
        DateTime heldLeaseUntilUtc,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var row = _hooks.Single(h => h.Claim.HookId == hookId);
            // Mirror PG CAS: still Pending, still locked by this claim, lease token matches.
            if (row.Status != "Pending"
                || !row.Locked
                || row.Claim.LeaseUntilUtc != heldLeaseUntilUtc)
                return Task.FromResult(false);
            row.RenewCount++;
            return Task.FromResult(true);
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

    public Task MarkNeedsReceptorAsync(Guid hookId, string errorCode, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        lock (_gate)
        {
            var row = _hooks.Single(h => h.Claim.HookId == hookId);
            if (row.Status is "Issued" or "Failed")
                throw new InvalidOperationException($"Hook {hookId} is already {row.Status}.");
            if (row.Status == "NeedsReceptor")
                return Task.CompletedTask;
            row.Status = "NeedsReceptor";
            row.LastErrorCode = errorCode.Trim();
            row.Locked = false;
            return Task.CompletedTask;
        }
    }

    public Task<bool> RequeueFailedAsync(Guid hookId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var row = _hooks.SingleOrDefault(h => h.Claim.HookId == hookId);
            if (row is null || row.Status != "Failed")
                return Task.FromResult(false);
            if (!SubscriptionInvoiceHook.IsTerminalFailClosedCode(row.LastErrorCode ?? string.Empty))
                return Task.FromResult(false);
            row.Status = "Pending";
            row.LastErrorCode = null;
            row.FiscalDocumentId = null;
            row.Locked = false;
            return Task.FromResult(true);
        }
    }
}
