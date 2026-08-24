using ErrorOr;

namespace ArggonStores.Application.Stores;

public interface ICashShiftService
{
    Task<ErrorOr<CashShiftResponse>> StartShiftAsync(Guid storeId, Guid cashierId, StartShiftRequest request, CancellationToken cancellationToken = default);
    Task<CashShiftResponse> EndShiftAsync(Guid cashierId, EndShiftRequest request, CancellationToken cancellationToken = default);
    Task<CashTransactionResponse> PayInAsync(Guid cashierId, PayInRequest request, CancellationToken cancellationToken = default);
    Task<CashTransactionResponse> PayOutAsync(Guid cashierId, PayOutRequest request, CancellationToken cancellationToken = default);
    Task<CashShiftResponse?> GetCurrentShiftAsync(Guid cashierId, CancellationToken cancellationToken = default);
    Task<PaginatedResponse<CashShiftSummaryResponse>> GetShiftsAsync(Guid storeId, ShiftQueryParameters query, CancellationToken cancellationToken = default);
    Task<PaginatedResponse<CashShiftSummaryResponse>> GetPendingReconciliationAsync(Guid storeId, ShiftQueryParameters query, CancellationToken cancellationToken = default);
    Task<CashShiftReportResponse?> GetShiftReportAsync(Guid shiftId, Guid storeId, Guid callerId, bool isManager, CancellationToken cancellationToken = default);
    Task<bool> HasOpenShiftAsync(Guid cashierId, CancellationToken cancellationToken = default);
    Task<CashShiftSummaryResponse> ApproveAsync(Guid shiftId, Guid storeId, Guid approverId, CancellationToken cancellationToken = default);
    Task<CashShiftSummaryResponse> AdjustAsync(Guid shiftId, Guid storeId, Guid userId, AdjustShiftRequest request, CancellationToken cancellationToken = default);
    Task RecordSaleAsync(Guid cashierId, Guid saleId, decimal amount, CancellationToken cancellationToken = default);
    Task RecordVoidAsync(Guid saleId, decimal amount, CancellationToken cancellationToken = default);
}
