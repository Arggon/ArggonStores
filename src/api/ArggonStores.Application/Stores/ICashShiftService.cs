namespace ArggonStores.Application.Stores;

public interface ICashShiftService
{
    Task<CashShiftResponse> StartShiftAsync(Guid storeId, Guid cashierId, StartShiftRequest request);
    Task<CashShiftResponse> EndShiftAsync(Guid cashierId, EndShiftRequest request);
    Task<CashTransactionResponse> PayInAsync(Guid cashierId, PayInRequest request);
    Task<CashTransactionResponse> PayOutAsync(Guid cashierId, PayOutRequest request);
    Task<CashShiftResponse?> GetCurrentShiftAsync(Guid cashierId);
    Task<PaginatedResponse<CashShiftSummaryResponse>> GetShiftsAsync(Guid storeId, ShiftQueryParameters query);
    Task<CashShiftReportResponse?> GetShiftReportAsync(Guid shiftId, Guid storeId, Guid callerId, bool isManager);
    Task<bool> HasOpenShiftAsync(Guid cashierId);
    Task RecordSaleAsync(Guid cashierId, Guid saleId, decimal amount);
    Task RecordVoidAsync(Guid saleId, decimal amount);
}
