using ArggonStores.Shared;
using ArggonStores.Shared.CashShift;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for cash shift operations with query caching.
/// Covers shift lifecycle (open/close), cash movements, and reconciliation approval.
/// </summary>
public interface ICashShiftService
{
    /// <summary>Gets the currently open shift for the current store/cashier.</summary>
    Task<QueryResult<CashShiftResponse>> GetCurrentShiftAsync(CancellationToken ct = default);
    /// <summary>Starts a new cash shift.</summary>
    Task<CashShiftResponse> StartShiftAsync(StartShiftRequest request, CancellationToken ct = default);
    /// <summary>Ends the current cash shift.</summary>
    Task<CashShiftResponse> EndShiftAsync(EndShiftRequest request, CancellationToken ct = default);
    /// <summary>Registers a cash pay-in (add) movement.</summary>
    Task<CashTransactionResponse> PayInAsync(PayInRequest request, CancellationToken ct = default);
    /// <summary>Registers a cash pay-out (withdrawal) movement.</summary>
    Task<CashTransactionResponse> PayOutAsync(PayOutRequest request, CancellationToken ct = default);
    /// <summary>Gets a paginated list of shifts, optionally filtered by cashier and date range.</summary>
    Task<QueryResult<PaginatedResponse<CashShiftSummary>>> GetShiftsAsync(
        int page, int pageSize, Guid? cashierId,
        DateTime? from, DateTime? to, CancellationToken ct = default);
    /// <summary>Gets the full report for a specific shift.</summary>
    Task<QueryResult<CashShiftReport>> GetShiftReportAsync(string shiftId, CancellationToken ct = default);
    /// <summary>Gets the paginated list of shifts pending reconciliation.</summary>
    Task<QueryResult<PaginatedResponse<CashShiftSummary>>> GetPendingReconciliationAsync(
        int page, int pageSize, CancellationToken ct = default);
    /// <summary>Approves a shift reconciliation.</summary>
    Task<CashShiftResponse> ApproveAsync(Guid shiftId, CancellationToken ct = default);
    /// <summary>Adjusts a shift's declared amounts.</summary>
    Task<CashShiftResponse> AdjustAsync(Guid shiftId, AdjustShiftRequest request, CancellationToken ct = default);
}
