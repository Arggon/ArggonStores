using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #1266 ops resolution: when the compare-and-swap loses (a stale park code or a hook that moved
/// state between the read and the write), <see cref="PlatformInvoiceOpsService"/> fails with
/// <c>LOST_COMPARE_AND_SWAP</c> and writes **no** <c>PlatformAudits</c> row / no save. The API-level
/// refusals cover the pre-checks; this covers the post-read race window.
/// </summary>
public class PlatformInvoiceOpsServiceConflictTests
{
    private static readonly Guid StoreId = Guid.Parse("a1266201-0000-4000-8000-000000000001");
    private static readonly Guid HookId = Guid.Parse("a1266202-0000-4000-8000-000000000002");
    private static readonly DateTime Now = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly TodayArt = PlatformCbteFchWindow.ToIssueDate(Now);

    [Fact]
    public async Task Requeue_WhenCasLoses_ThrowsLostCompareAndSwap_AndWritesNoAudit()
    {
        var harness = NewHarness(casResult: false);
        var request = new RequeueParkedInvoiceHookRequest
        {
            InvoiceDate = TodayArt,
            Reason = "valid inside-window re-date",
        };

        var ex = await Assert.ThrowsAsync<PlatformInvoiceHookConflictException>(
            () => harness.Service.RequeueWithInvoiceDateAsync(HookId, request, NewActor()));

        Assert.Equal(PlatformInvoiceHookConflictException.LostCompareAndSwap, ex.Code);
        Assert.Empty(harness.Audits.Added);
        Assert.Equal(0, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Close_WhenCasLoses_ThrowsLostCompareAndSwap_AndWritesNoAudit()
    {
        var harness = NewHarness(casResult: false);
        var request = new CloseParkedInvoiceHookRequest
        {
            Reason = "refund issued before any Factura C; ticket #1328; two-person approval",
        };

        var ex = await Assert.ThrowsAsync<PlatformInvoiceHookConflictException>(
            () => harness.Service.CloseAsNotInvoiceableAsync(HookId, request, NewActor()));

        Assert.Equal(PlatformInvoiceHookConflictException.LostCompareAndSwap, ex.Code);
        Assert.Empty(harness.Audits.Added);
        Assert.Equal(0, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Close_WhenCasWins_WritesExactlyOneAuditRow()
    {
        // Control for the two lost-CAS tests: the same harness succeeds when the CAS reports a win.
        var harness = NewHarness(casResult: true);
        var request = new CloseParkedInvoiceHookRequest
        {
            Reason = "duplicate comprobante already covers this charge; ticket #1328; two-person approval",
        };

        var result = await harness.Service.CloseAsNotInvoiceableAsync(HookId, request, NewActor());

        Assert.NotNull(result);
        Assert.Equal("NotInvoiceable", result!.Status);
        var audit = Assert.Single(harness.Audits.Added);
        Assert.Equal(PlatformAudit.Actions.InvoiceHookCloseNotInvoiceable, audit.Action);
        Assert.Equal(HookId.ToString("D"), audit.ResourceId);
        Assert.Equal(1, harness.UnitOfWork.SaveCount);
    }

    private static PlatformInvoiceOpsServiceHarness NewHarness(bool casResult) => new(casResult);

    private static PlatformAuditActor NewActor() => new()
    {
        ActorOid = "d1266203-0000-4000-8000-000000000003",
        ActorTid = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
        AuthTime = new DateTimeOffset(Now).ToUnixTimeSeconds(),
        CorrelationId = Guid.NewGuid(),
    };

    private sealed class PlatformInvoiceOpsServiceHarness
    {
        public PlatformInvoiceOpsServiceHarness(bool casResult)
        {
            Repository = new StubRepository(casResult);
            Audits = new RecordingAuditRepository();
            UnitOfWork = new StubUnitOfWork();
            Service = new PlatformInvoiceOpsService(
                new StubTenantContext(),
                Repository,
                Audits,
                UnitOfWork,
                new FakeTimeProvider(Now),
                NullLogger<PlatformInvoiceOpsService>.Instance);
        }

        public StubRepository Repository { get; }
        public RecordingAuditRepository Audits { get; }
        public StubUnitOfWork UnitOfWork { get; }
        public PlatformInvoiceOpsService Service { get; }
    }

    private sealed class StubRepository : IPlatformInvoiceOpsRepository
    {
        private readonly bool _casResult;

        public StubRepository(bool casResult) => _casResult = casResult;

        public Task<IReadOnlyList<ParkedInvoiceHookRow>> ListParkedNeedsReceptorAsync(
            int limit, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ParkedInvoiceHookRow>>([]);

        public Task<ParkedInvoiceSummary> GetParkedSummaryAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ParkedInvoiceSummary([], 0, null));

        public Task<ParkedInvoiceHookState?> FindHookStateAsync(
            Guid hookId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ParkedInvoiceHookState?>(new ParkedInvoiceHookState(
                HookId,
                StoreId,
                PlatformCbteFchWindow.ErrorOutsideCbteFchWindow,
                (int)SubscriptionInvoiceHookStatus.NeedsReceptor,
                Now.AddDays(-20),
                InvoiceDateOverride: null,
                HasInvoiceRow: false));

        public Task<bool> TryRequeueWithInvoiceDateAsync(
            Guid hookId,
            Guid storeId,
            string expectedErrorCode,
            DateOnly invoiceDate,
            DateTime utcNow,
            CancellationToken cancellationToken = default) => Task.FromResult(_casResult);

        public Task<bool> TryCloseAsNotInvoiceableAsync(
            Guid hookId,
            Guid storeId,
            string expectedErrorCode,
            DateTime utcNow,
            CancellationToken cancellationToken = default) => Task.FromResult(_casResult);
    }

    private sealed class RecordingAuditRepository : IPlatformAuditRepository
    {
        public List<PlatformAudit> Added { get; } = [];

        public Task AddAsync(PlatformAudit audit, CancellationToken cancellationToken = default)
        {
            Added.Add(audit);
            return Task.CompletedTask;
        }
    }

    private sealed class StubUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default) => operation(cancellationToken);

        public void ClearChangeTracker()
        {
        }
    }

    private sealed class StubTenantContext : ITenantContext
    {
        public bool HasStore => false;
        public bool IsPlatform => true;
        public Guid StoreId => throw new InvalidOperationException("no store");
        public IDisposable RunAs(Guid storeId, string reason) => new NoopDisposable();
        public IDisposable RunAsPlatform(string reason) => new NoopDisposable();

        private sealed class NoopDisposable : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
