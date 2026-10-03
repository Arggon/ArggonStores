using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.CashShift;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Stores;

public class CashShiftService : ICashShiftService
{
    private readonly ICashShiftRepository _cashShiftRepository;
    private readonly ICashTransactionRepository _cashTransactionRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly IDbExceptionInspector _dbExceptionInspector;
    private readonly ILogger<CashShiftService> _logger;

    public CashShiftService(
        ICashShiftRepository cashShiftRepository,
        ICashTransactionRepository cashTransactionRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IStoreSettingsService storeSettingsService,
        IDbExceptionInspector dbExceptionInspector,
        ILogger<CashShiftService> logger)
    {
        _cashShiftRepository = cashShiftRepository;
        _cashTransactionRepository = cashTransactionRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _storeSettingsService = storeSettingsService;
        _dbExceptionInspector = dbExceptionInspector;
        _logger = logger;
    }

    public async Task<ErrorOr<CashShiftResponse>> StartShiftAsync(Guid storeId, Guid cashierId, StartShiftRequest request, CancellationToken cancellationToken = default)
    {
        if (request.OpeningBalance < 0)
            return Error.Validation(description: "El monto de apertura no puede ser negativo");

        var existingShift = await _cashShiftRepository.GetOpenShiftByCashierAsync(cashierId, cancellationToken);
        if (existingShift != null)
            return Error.Validation(description: "Ya tienes un turno abierto");

        var shift = new CashShift
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            CashierId = cashierId,
            OpenedAt = DateTime.UtcNow,
            OpeningBalance = request.OpeningBalance,
            ExpectedBalance = request.OpeningBalance,
            Status = CashShiftStatus.Open,
            Notes = request.Notes
        };

        await _cashShiftRepository.AddAsync(shift, cancellationToken);

        var transaction = new CashTransaction
        {
            Id = Guid.NewGuid(),
            CashShiftId = shift.Id,
            Type = CashTransactionType.Opening,
            Amount = request.OpeningBalance,
            CreatedAt = DateTime.UtcNow
        };

        await _cashTransactionRepository.AddAsync(transaction, cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
        {
            _logger.LogWarning(ex, "Unique violation while opening cash shift for cashier {CashierId}", cashierId);
            return Error.Validation(description: "Ya tienes un turno abierto");
        }

        var cashier = await _userRepository.GetByIdAsync(cashierId, cancellationToken);

        return new CashShiftResponse
        {
            Id = shift.Id,
            StoreId = shift.StoreId,
            CashierId = shift.CashierId,
            CashierName = cashier?.FullName ?? "Unknown",
            OpenedAt = shift.OpenedAt,
            OpeningBalance = shift.OpeningBalance,
            ExpectedBalance = shift.ExpectedBalance,
            Status = shift.Status.ToString(),
            ReconciliationStatus = shift.ReconciliationStatus.ToString(),
            ApprovedByUserId = shift.ApprovedByUserId,
            ApprovedAt = shift.ApprovedAt,
            AdjustedByUserId = shift.AdjustedByUserId,
            AdjustedAt = shift.AdjustedAt,
            AdjustmentNote = shift.AdjustmentNote,
            Notes = shift.Notes
        };
    }

    public async Task<CashShiftResponse> EndShiftAsync(Guid cashierId, EndShiftRequest request, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetOpenShiftByCashierAsync(cashierId, cancellationToken);
        if (shift == null)
            throw new InvalidOperationException("No tienes un turno abierto");

        if (request.ClosingBalance < 0)
            throw new DomainValidationException("El monto de cierre no puede ser negativo");

        var transactions = await _cashTransactionRepository.GetByShiftAsync(shift.Id, cancellationToken);
        shift.ExpectedBalance = CalculateExpectedBalance(shift.OpeningBalance, transactions);

        shift.ClosedAt = DateTime.UtcNow;
        shift.ClosingBalance = request.ClosingBalance;
        shift.Difference = request.ClosingBalance - shift.ExpectedBalance;
        shift.Status = CashShiftStatus.Closed;
        shift.ReconciliationStatus = shift.Difference == 0 ? CashReconciliationStatus.Approved : CashReconciliationStatus.Pending;
        shift.Notes = request.Notes;

        _cashShiftRepository.Update(shift);

        if (shift.Difference != 0)
        {
            var adjustment = new CashTransaction
            {
                Id = Guid.NewGuid(),
                CashShiftId = shift.Id,
                Type = CashTransactionType.ClosingAdjustment,
                Amount = Math.Abs(shift.Difference.Value),
                CreatedAt = DateTime.UtcNow,
                Notes = shift.Difference > 0 ? "Sobrante" : "Faltante"
            };
            await _cashTransactionRepository.AddAsync(adjustment, cancellationToken);
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainValidationException("El turno fue cerrado o modificado por otra operación");
        }

        var cashier = await _userRepository.GetByIdAsync(cashierId, cancellationToken);

        return new CashShiftResponse
        {
            Id = shift.Id,
            StoreId = shift.StoreId,
            CashierId = shift.CashierId,
            CashierName = cashier?.FullName ?? "Unknown",
            OpenedAt = shift.OpenedAt,
            ClosedAt = shift.ClosedAt,
            OpeningBalance = shift.OpeningBalance,
            ClosingBalance = shift.ClosingBalance,
            ExpectedBalance = shift.ExpectedBalance,
            Difference = shift.Difference,
            Status = shift.Status.ToString(),
            ReconciliationStatus = shift.ReconciliationStatus.ToString(),
            ApprovedByUserId = shift.ApprovedByUserId,
            ApprovedAt = shift.ApprovedAt,
            AdjustedByUserId = shift.AdjustedByUserId,
            AdjustedAt = shift.AdjustedAt,
            AdjustmentNote = shift.AdjustmentNote,
            Notes = shift.Notes
        };
    }

    public async Task<CashTransactionResponse> PayInAsync(Guid cashierId, PayInRequest request, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetOpenShiftByCashierAsync(cashierId, cancellationToken);
        if (shift == null)
            throw new InvalidOperationException("No tienes un turno abierto");

        if (request.Amount <= 0)
            throw new InvalidOperationException("El monto debe ser mayor a cero");

        var transaction = new CashTransaction
        {
            Id = Guid.NewGuid(),
            CashShiftId = shift.Id,
            Type = CashTransactionType.PayIn,
            Amount = request.Amount,
            CreatedAt = DateTime.UtcNow,
            Notes = request.Notes
        };

        await _cashTransactionRepository.AddAsync(transaction, cancellationToken);

        shift.ExpectedBalance += request.Amount;
        _cashShiftRepository.Update(shift);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainValidationException("El turno fue cerrado o modificado por otra operación");
        }

        return new CashTransactionResponse
        {
            Id = transaction.Id,
            CashShiftId = transaction.CashShiftId,
            Type = transaction.Type.ToString(),
            Amount = transaction.Amount,
            CreatedAt = transaction.CreatedAt,
            Notes = transaction.Notes
        };
    }

    public async Task<CashTransactionResponse> PayOutAsync(Guid cashierId, PayOutRequest request, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetOpenShiftByCashierAsync(cashierId, cancellationToken);
        if (shift == null)
            throw new InvalidOperationException("No tienes un turno abierto");

        if (request.Amount <= 0)
            throw new InvalidOperationException("El monto debe ser mayor a cero");

        var transaction = new CashTransaction
        {
            Id = Guid.NewGuid(),
            CashShiftId = shift.Id,
            Type = CashTransactionType.Withdrawal,
            Amount = request.Amount,
            CreatedAt = DateTime.UtcNow,
            Notes = request.Notes
        };

        await _cashTransactionRepository.AddAsync(transaction, cancellationToken);

        shift.ExpectedBalance -= request.Amount;
        _cashShiftRepository.Update(shift);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainValidationException("El turno fue cerrado o modificado por otra operación");
        }

        return new CashTransactionResponse
        {
            Id = transaction.Id,
            CashShiftId = transaction.CashShiftId,
            Type = transaction.Type.ToString(),
            Amount = transaction.Amount,
            CreatedAt = transaction.CreatedAt,
            Notes = transaction.Notes
        };
    }

    public async Task<CashShiftResponse?> GetCurrentShiftAsync(Guid cashierId, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetOpenShiftByCashierAsync(cashierId, cancellationToken);
        if (shift == null) return null;

        var cashier = await _userRepository.GetByIdAsync(cashierId, cancellationToken);
        var transactions = await _cashTransactionRepository.GetByShiftAsync(shift.Id, cancellationToken);

        return new CashShiftResponse
        {
            Id = shift.Id,
            StoreId = shift.StoreId,
            CashierId = shift.CashierId,
            CashierName = cashier?.FullName ?? "Unknown",
            OpenedAt = shift.OpenedAt,
            OpeningBalance = shift.OpeningBalance,
            ExpectedBalance = shift.ExpectedBalance,
            Status = shift.Status.ToString(),
            ReconciliationStatus = shift.ReconciliationStatus.ToString(),
            ApprovedByUserId = shift.ApprovedByUserId,
            ApprovedAt = shift.ApprovedAt,
            AdjustedByUserId = shift.AdjustedByUserId,
            AdjustedAt = shift.AdjustedAt,
            AdjustmentNote = shift.AdjustmentNote,
            Notes = shift.Notes,
            TransactionCount = transactions.Count,
            TotalSales = transactions.Where(t => t.Type == CashTransactionType.Sale).Sum(t => t.Amount),
            TotalCardPayments = 0,
            TotalCashPayments = transactions.Where(t => t.Type == CashTransactionType.Sale).Sum(t => t.Amount),
            TotalPayIns = transactions.Where(t => t.Type == CashTransactionType.PayIn).Sum(t => t.Amount),
            TotalPayOuts = transactions.Where(t => t.Type == CashTransactionType.Withdrawal).Sum(t => t.Amount),
            TotalVoids = transactions.Where(t => t.Type == CashTransactionType.Void).Sum(t => t.Amount)
        };
    }

    public async Task<PaginatedResponse<CashShiftSummary>> GetShiftsAsync(Guid storeId, ShiftQueryParameters query, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        // Store-local day bounds (task storelocal-bounds-siblings): the shift
        // history applies the SAME convention as the sales-history date filter
        // (spec cash-management-026 binds the two) — with a configured store
        // timezone the picked Desde/Hasta calendar dates are store-local wall
        // clock, so a shift opened at 23:30 local stays under its local day
        // instead of leaking into the next UTC day. Stores without a
        // resolvable timezone keep the legacy UTC-day expansion. The
        // repository receives final UTC instants; it owns no day semantics.
        var settings = await _storeSettingsService.GetAsync(storeId, cancellationToken);
        var storeTimeZone = SaleService.TryResolveTimeZone(settings?.Timezone);
        var (fromUtc, toUtcExclusive) = SaleService.ResolveSalesHistoryBounds(query.From, query.To, storeTimeZone);

        var shifts = await _cashShiftRepository.GetShiftsByStoreAsync(storeId, page, pageSize, query.CashierId, fromUtc, toUtcExclusive, cancellationToken);
        var totalCount = await _cashShiftRepository.GetShiftCountByStoreAsync(storeId, query.CashierId, fromUtc, toUtcExclusive, cancellationToken);

        var items = shifts.Select(s => new CashShiftSummary
        {
            Id = s.Id,
            CashierName = s.Cashier?.FullName ?? "Unknown",
            OpenedAt = s.OpenedAt,
            ClosedAt = s.ClosedAt,
            OpeningBalance = s.OpeningBalance,
            ClosingBalance = s.ClosingBalance,
            ExpectedBalance = s.ExpectedBalance,
            Difference = s.Difference,
            Status = s.Status.ToString(),
            ReconciliationStatus = s.ReconciliationStatus.ToString(),
            ApprovedByUserId = s.ApprovedByUserId,
            ApprovedAt = s.ApprovedAt,
            AdjustedByUserId = s.AdjustedByUserId,
            AdjustedAt = s.AdjustedAt,
            AdjustmentNote = s.AdjustmentNote
        }).ToList();

        return new PaginatedResponse<CashShiftSummary>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<PaginatedResponse<CashShiftSummary>> GetPendingReconciliationAsync(Guid storeId, ShiftQueryParameters query, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var shifts = await _cashShiftRepository.GetPendingReconciliationByStoreAsync(storeId, page, pageSize, cancellationToken);
        var totalCount = await _cashShiftRepository.GetPendingReconciliationCountByStoreAsync(storeId, cancellationToken);

        var items = shifts.Select(s => new CashShiftSummary
        {
            Id = s.Id,
            CashierName = s.Cashier?.FullName ?? "Unknown",
            OpenedAt = s.OpenedAt,
            ClosedAt = s.ClosedAt,
            OpeningBalance = s.OpeningBalance,
            ClosingBalance = s.ClosingBalance,
            ExpectedBalance = s.ExpectedBalance,
            Difference = s.Difference,
            Status = s.Status.ToString(),
            ReconciliationStatus = s.ReconciliationStatus.ToString(),
            ApprovedByUserId = s.ApprovedByUserId,
            ApprovedAt = s.ApprovedAt,
            AdjustedByUserId = s.AdjustedByUserId,
            AdjustedAt = s.AdjustedAt,
            AdjustmentNote = s.AdjustmentNote
        }).ToList();

        return new PaginatedResponse<CashShiftSummary>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<CashShiftReport?> GetShiftReportAsync(Guid shiftId, Guid storeId, Guid callerId, bool isManager, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetByIdAsync(shiftId, cancellationToken);
        if (shift == null || shift.StoreId != storeId) return null;

        if (!isManager && shift.CashierId != callerId)
            throw new UnauthorizedAccessException();

        var transactions = await _cashTransactionRepository.GetByShiftAsync(shiftId, cancellationToken);
        var cashier = await _userRepository.GetByIdAsync(shift.CashierId, cancellationToken);

        var salesTransactions = transactions.Where(t => t.Type == CashTransactionType.Sale).ToList();
        var payInTransactions = transactions.Where(t => t.Type == CashTransactionType.PayIn).ToList();
        var payOutTransactions = transactions.Where(t => t.Type == CashTransactionType.Withdrawal).ToList();
        var voidTransactions = transactions.Where(t => t.Type == CashTransactionType.Void).ToList();

        var summary = new CashShiftReportSummary
        {
            TotalSales = salesTransactions.Sum(t => t.Amount),
            TotalCardPayments = 0,
            TotalCashPayments = salesTransactions.Sum(t => t.Amount),
            TotalPayIns = payInTransactions.Sum(t => t.Amount),
            TotalPayOuts = payOutTransactions.Sum(t => t.Amount),
            TotalVoids = voidTransactions.Sum(t => t.Amount),
            TransactionCount = transactions.Count,
            AverageSale = salesTransactions.Count > 0 ? salesTransactions.Average(t => t.Amount) : 0
        };

        return new CashShiftReport
        {
            Shift = new CashShiftResponse
            {
                Id = shift.Id,
                StoreId = shift.StoreId,
                CashierId = shift.CashierId,
                CashierName = cashier?.FullName ?? "Unknown",
                OpenedAt = shift.OpenedAt,
                ClosedAt = shift.ClosedAt,
                OpeningBalance = shift.OpeningBalance,
                ClosingBalance = shift.ClosingBalance,
                ExpectedBalance = shift.ExpectedBalance,
                Difference = shift.Difference,
                Status = shift.Status.ToString(),
                ReconciliationStatus = shift.ReconciliationStatus.ToString(),
                ApprovedByUserId = shift.ApprovedByUserId,
                ApprovedAt = shift.ApprovedAt,
                AdjustedByUserId = shift.AdjustedByUserId,
                AdjustedAt = shift.AdjustedAt,
                AdjustmentNote = shift.AdjustmentNote,
                Notes = shift.Notes
            },
            Summary = summary,
            Transactions = transactions.Select(t => new CashTransactionResponse
            {
                Id = t.Id,
                CashShiftId = t.CashShiftId,
                Type = t.Type.ToString(),
                Amount = t.Amount,
                ReferenceType = t.ReferenceType,
                ReferenceId = t.ReferenceId,
                CreatedAt = t.CreatedAt,
                Notes = t.Notes
            }).ToList()
        };
    }

    public async Task<CashShiftSummary> ApproveAsync(Guid shiftId, Guid storeId, Guid approverId, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetByIdWithCashierAsync(shiftId, cancellationToken);
        if (shift == null || shift.StoreId != storeId)
            throw new InvalidOperationException("Turno no encontrado");

        if (shift.Status != CashShiftStatus.Closed)
            throw new InvalidOperationException("El turno no está cerrado");

        if (shift.ReconciliationStatus != CashReconciliationStatus.Pending)
            throw new InvalidOperationException("El turno ya fue reconciliado");

        var settingsResult = await _storeSettingsService.GetOrEnsureAsync(storeId, cancellationToken);
        if (settingsResult.IsError)
            throw new InvalidOperationException("No se pudieron leer los settings de la tienda");

        if (settingsResult.Value.RequireIndependentApprover && approverId == shift.CashierId)
            throw new DomainValidationException("No puedes reconciliar tu propio turno");

        shift.ReconciliationStatus = CashReconciliationStatus.Approved;
        shift.ApprovedByUserId = approverId;
        shift.ApprovedAt = DateTime.UtcNow;

        _cashShiftRepository.Update(shift);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainValidationException("El turno fue modificado por otra operación");
        }

        return new CashShiftSummary
        {
            Id = shift.Id,
            CashierName = shift.Cashier?.FullName ?? "Unknown",
            OpenedAt = shift.OpenedAt,
            ClosedAt = shift.ClosedAt,
            OpeningBalance = shift.OpeningBalance,
            ClosingBalance = shift.ClosingBalance,
            ExpectedBalance = shift.ExpectedBalance,
            Difference = shift.Difference,
            Status = shift.Status.ToString(),
            ReconciliationStatus = shift.ReconciliationStatus.ToString(),
            ApprovedByUserId = shift.ApprovedByUserId,
            ApprovedAt = shift.ApprovedAt,
            AdjustedByUserId = shift.AdjustedByUserId,
            AdjustedAt = shift.AdjustedAt,
            AdjustmentNote = shift.AdjustmentNote
        };
    }

    public async Task<CashShiftSummary> AdjustAsync(Guid shiftId, Guid storeId, Guid userId, AdjustShiftRequest request, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetByIdWithCashierAsync(shiftId, cancellationToken);
        if (shift == null || shift.StoreId != storeId)
            throw new InvalidOperationException("Turno no encontrado");

        if (shift.Status != CashShiftStatus.Closed)
            throw new InvalidOperationException("El turno no está cerrado");

        if (shift.ReconciliationStatus != CashReconciliationStatus.Pending)
            throw new InvalidOperationException("El turno ya fue reconciliado");

        var settingsResult = await _storeSettingsService.GetOrEnsureAsync(storeId, cancellationToken);
        if (settingsResult.IsError)
            throw new InvalidOperationException("No se pudieron leer los settings de la tienda");

        if (settingsResult.Value.RequireIndependentApprover && userId == shift.CashierId)
            throw new DomainValidationException("No puedes reconciliar tu propio turno");

        if (request.NewClosingBalance < 0)
            throw new DomainValidationException("El monto de cierre no puede ser negativo");

        var transactions = await _cashTransactionRepository.GetByShiftAsync(shift.Id, cancellationToken);
        var originalAdjustment = transactions
            .Where(t => t.Type == CashTransactionType.ClosingAdjustment && t.Amount > 0)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefault();

        if (originalAdjustment != null)
        {
            await _cashTransactionRepository.AddAsync(new CashTransaction
            {
                Id = Guid.NewGuid(),
                CashShiftId = shift.Id,
                Type = CashTransactionType.ClosingAdjustment,
                Amount = -originalAdjustment.Amount,
                CreatedAt = DateTime.UtcNow,
                Notes = $"Reversión de ajuste de cierre ({originalAdjustment.Notes ?? "ajuste"})"
            }, cancellationToken);
        }

        var newDifference = request.NewClosingBalance - shift.ExpectedBalance;

        if (newDifference != 0)
        {
            var notes = newDifference > 0 ? "Sobrante" : "Faltante";
            if (!string.IsNullOrWhiteSpace(request.Note))
                notes = $"{notes} - {request.Note}";

            await _cashTransactionRepository.AddAsync(new CashTransaction
            {
                Id = Guid.NewGuid(),
                CashShiftId = shift.Id,
                Type = CashTransactionType.ClosingAdjustment,
                Amount = Math.Abs(newDifference),
                CreatedAt = DateTime.UtcNow,
                Notes = notes
            }, cancellationToken);
        }

        shift.ClosingBalance = request.NewClosingBalance;
        shift.Difference = newDifference;
        shift.AdjustmentNote = request.Note;
        shift.AdjustedByUserId = userId;
        shift.AdjustedAt = DateTime.UtcNow;
        shift.ReconciliationStatus = CashReconciliationStatus.Pending;

        _cashShiftRepository.Update(shift);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainValidationException("El turno fue modificado por otra operación");
        }

        return new CashShiftSummary
        {
            Id = shift.Id,
            CashierName = shift.Cashier?.FullName ?? "Unknown",
            OpenedAt = shift.OpenedAt,
            ClosedAt = shift.ClosedAt,
            OpeningBalance = shift.OpeningBalance,
            ClosingBalance = shift.ClosingBalance,
            ExpectedBalance = shift.ExpectedBalance,
            Difference = shift.Difference,
            Status = shift.Status.ToString(),
            ReconciliationStatus = shift.ReconciliationStatus.ToString(),
            ApprovedByUserId = shift.ApprovedByUserId,
            ApprovedAt = shift.ApprovedAt,
            AdjustedByUserId = shift.AdjustedByUserId,
            AdjustedAt = shift.AdjustedAt,
            AdjustmentNote = shift.AdjustmentNote
        };
    }

    public async Task<bool> HasOpenShiftAsync(Guid cashierId, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetOpenShiftByCashierAsync(cashierId, cancellationToken);
        return shift != null;
    }

    public async Task RecordSaleAsync(Guid cashierId, Guid saleId, decimal amount, CancellationToken cancellationToken = default)
    {
        var shift = await _cashShiftRepository.GetOpenShiftByCashierAsync(cashierId, cancellationToken);
        if (shift == null)
            throw new DomainValidationException("No hay turno de caja abierto");

        var transaction = new CashTransaction
        {
            Id = Guid.NewGuid(),
            CashShiftId = shift.Id,
            Type = CashTransactionType.Sale,
            Amount = amount,
            ReferenceType = "Sale",
            ReferenceId = saleId,
            CreatedAt = DateTime.UtcNow,
            Notes = "cash"
        };

        await _cashTransactionRepository.AddAsync(transaction, cancellationToken);

        shift.ExpectedBalance += amount;
        _cashShiftRepository.Update(shift);
    }

    public async Task RecordVoidAsync(Guid saleId, decimal amount, CancellationToken cancellationToken = default)
    {
        var originatingShift = await _cashShiftRepository.GetBySaleReferenceAsync(saleId, cancellationToken);
        if (originatingShift == null)
            throw new DomainValidationException("No se encontró el turno que registró la venta");

        CashShift targetShift;
        if (originatingShift.Status == CashShiftStatus.Open)
        {
            targetShift = originatingShift;
        }
        else
        {
            targetShift = await _cashShiftRepository.GetOpenShiftByCashierAsync(originatingShift.CashierId, cancellationToken)
                ?? throw new DomainValidationException("No hay turno de caja abierto");
        }

        var transaction = new CashTransaction
        {
            Id = Guid.NewGuid(),
            CashShiftId = targetShift.Id,
            Type = CashTransactionType.Void,
            Amount = amount,
            ReferenceType = "Sale",
            ReferenceId = saleId,
            CreatedAt = DateTime.UtcNow,
            Notes = "Venta anulada"
        };

        await _cashTransactionRepository.AddAsync(transaction, cancellationToken);

        targetShift.ExpectedBalance -= amount;
        _cashShiftRepository.Update(targetShift);
    }

    private static decimal CalculateExpectedBalance(decimal openingBalance, List<CashTransaction> transactions)
    {
        var sales = transactions.Where(t => t.Type == CashTransactionType.Sale).Sum(t => t.Amount);
        var payIns = transactions.Where(t => t.Type == CashTransactionType.PayIn).Sum(t => t.Amount);
        var withdrawals = transactions.Where(t => t.Type == CashTransactionType.Withdrawal).Sum(t => t.Amount);
        var voids = transactions.Where(t => t.Type == CashTransactionType.Void).Sum(t => t.Amount);

        return openingBalance + sales + payIns - withdrawals - voids;
    }
}
