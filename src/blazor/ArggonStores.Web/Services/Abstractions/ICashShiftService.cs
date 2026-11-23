using ArggonStores.Shared;
using ArggonStores.Shared.CashShift;

namespace ArggonStores.Web.Services.Abstractions;





public interface ICashShiftService
{

    Task<QueryResult<CashShiftResponse>> GetCurrentShiftAsync(CancellationToken ct = default);

    Task<CashShiftResponse> StartShiftAsync(StartShiftRequest request, CancellationToken ct = default);

    Task<CashShiftResponse> EndShiftAsync(EndShiftRequest request, CancellationToken ct = default);

    Task<CashTransactionResponse> PayInAsync(PayInRequest request, CancellationToken ct = default);

    Task<CashTransactionResponse> PayOutAsync(PayOutRequest request, CancellationToken ct = default);

    Task<QueryResult<PaginatedResponse<CashShiftSummary>>> GetShiftsAsync(
        int page, int pageSize, Guid? cashierId,
        DateTime? from, DateTime? to, CancellationToken ct = default);

    Task<QueryResult<CashShiftReport>> GetShiftReportAsync(string shiftId, CancellationToken ct = default);

    Task<QueryResult<PaginatedResponse<CashShiftSummary>>> GetPendingReconciliationAsync(
        int page, int pageSize, CancellationToken ct = default);

    Task<CashShiftResponse> ApproveAsync(Guid shiftId, CancellationToken ct = default);

    Task<CashShiftResponse> AdjustAsync(Guid shiftId, AdjustShiftRequest request, CancellationToken ct = default);
}
