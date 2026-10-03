using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.CashShift;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;

namespace ArggonStores.Tests.Services;

public class CashShiftServiceTests
{
    private static CashShiftService CreateService(
        out Mock<ICashShiftRepository> cashShiftRepository,
        out Mock<ICashTransactionRepository> cashTransactionRepository,
        out Mock<IUserRepository> userRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IStoreSettingsService> settingsService)
    {
        cashShiftRepository = new Mock<ICashShiftRepository>();
        cashTransactionRepository = new Mock<ICashTransactionRepository>();
        userRepository = new Mock<IUserRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        settingsService = new Mock<IStoreSettingsService>();

        settingsService
            .Setup(s => s.GetOrEnsureAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSettingsDto
            {
                StoreId = Guid.NewGuid(),
                RequireIndependentApprover = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

        return new CashShiftService(
            cashShiftRepository.Object,
            cashTransactionRepository.Object,
            userRepository.Object,
            unitOfWork.Object,
            settingsService.Object,
            new NpgsqlDbExceptionInspector(),
            NullLogger<CashShiftService>.Instance);
    }

    private static CashShift BuildOpenShift(Guid cashierId, decimal openingBalance = 100m, Guid? id = null)
    {
        return new CashShift
        {
            Id = id ?? Guid.NewGuid(),
            StoreId = Guid.NewGuid(),
            CashierId = cashierId,
            OpenedAt = DateTime.UtcNow,
            OpeningBalance = openingBalance,
            ExpectedBalance = openingBalance,
            Status = CashShiftStatus.Open
        };
    }

    // ── StartShiftAsync ─────────────────────────────────────────────

    [Fact]
    public async Task StartShift_NegativeOpeningBalance_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var result = await service.StartShiftAsync(Guid.NewGuid(), Guid.NewGuid(), new StartShiftRequest { OpeningBalance = -1m });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("El monto de apertura no puede ser negativo", result.FirstError.Description);
    }

    [Fact]
    public async Task StartShift_WhenAlreadyHasOpenShift_ReturnsError()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var cashierId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildOpenShift(cashierId));

        var result = await service.StartShiftAsync(Guid.NewGuid(), cashierId, new StartShiftRequest { OpeningBalance = 100m });

        Assert.True(result.IsError);
        Assert.Equal("Ya tienes un turno abierto", result.FirstError.Description);
    }

    [Fact]
    public async Task StartShift_Success_AddsShiftAndOpeningTransactionAndSaves()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out var userRepository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        CashShift? addedShift = null;
        cashShiftRepository
            .Setup(r => r.AddAsync(It.IsAny<CashShift>(), It.IsAny<CancellationToken>()))
            .Callback<CashShift, CancellationToken>((s, _) => addedShift = s)
            .Returns(Task.CompletedTask);
        userRepository
            .Setup(r => r.GetByIdAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = cashierId, FullName = "Maria Perez" });

        var result = await service.StartShiftAsync(storeId, cashierId, new StartShiftRequest { OpeningBalance = 100m, Notes = "apertura" });

        Assert.False(result.IsError);
        Assert.NotNull(addedShift);
        Assert.Equal(storeId, addedShift.StoreId);
        Assert.Equal(cashierId, addedShift.CashierId);
        Assert.Equal(100m, addedShift.OpeningBalance);
        Assert.Equal(100m, addedShift.ExpectedBalance);
        Assert.Equal(CashShiftStatus.Open, addedShift.Status);
        Assert.Equal("apertura", addedShift.Notes);

        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.Opening &&
            t.Amount == 100m &&
            t.CashShiftId == addedShift.Id), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(addedShift.Id, result.Value.Id);
        Assert.Equal("Open", result.Value.Status);
        Assert.Equal("Maria Perez", result.Value.CashierName);
    }

    [Fact]
    public async Task StartShift_RaceUniqueViolation_ReturnsError()
    {
        var service = CreateService(out _, out _, out _, out var unitOfWork, out _);

        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("Save failed", new PostgresException(
                "duplicate key value violates unique constraint \"IX_CashShifts_CashierId_OpenedAt\"",
                "ERROR", "ERROR", "23505")));

        var result = await service.StartShiftAsync(Guid.NewGuid(), Guid.NewGuid(), new StartShiftRequest { OpeningBalance = 100m });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Ya tienes un turno abierto", result.FirstError.Description);
    }

    // ── EndShiftAsync ───────────────────────────────────────────────

    [Fact]
    public async Task EndShift_WithNoOpenShift_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CashShift?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.EndShiftAsync(Guid.NewGuid(), new EndShiftRequest { ClosingBalance = 100m }));

        Assert.Equal("No tienes un turno abierto", ex.Message);
    }

    [Fact]
    public async Task EndShift_NegativeClosingBalance_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var cashierId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildOpenShift(cashierId));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.EndShiftAsync(cashierId, new EndShiftRequest { ClosingBalance = -1m }));

        Assert.Equal("El monto de cierre no puede ser negativo", ex.Message);
    }

    [Fact]
    public async Task EndShift_MatchingBalance_ClosesShiftWithNoAdjustment()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await service.EndShiftAsync(cashierId, new EndShiftRequest { ClosingBalance = 100m });

        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.Status == CashShiftStatus.Closed &&
            s.ReconciliationStatus == CashReconciliationStatus.Approved &&
            s.ExpectedBalance == 100m &&
            s.Difference == 0m &&
            s.ClosingBalance == 100m)), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(CashShiftStatus.Closed.ToString(), result.Status);
        Assert.Equal(0m, result.Difference);
        Assert.Equal(CashReconciliationStatus.Approved.ToString(), result.ReconciliationStatus);
    }

    [Fact]
    public async Task EndShift_OverBalance_AddsClosingAdjustmentWithSobrante()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId, openingBalance: 100m);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await service.EndShiftAsync(cashierId, new EndShiftRequest { ClosingBalance = 150m });

        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ExpectedBalance == 100m && s.Difference == 50m &&
            s.ReconciliationStatus == CashReconciliationStatus.Pending)), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment &&
            t.Amount == 50m &&
            t.Notes == "Sobrante" &&
            t.CashShiftId == shift.Id), It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(50m, result.Difference);
        Assert.Equal(CashReconciliationStatus.Pending.ToString(), result.ReconciliationStatus);
    }

    [Fact]
    public async Task EndShift_ShortBalance_AddsClosingAdjustmentWithFaltante()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId, openingBalance: 100m);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await service.EndShiftAsync(cashierId, new EndShiftRequest { ClosingBalance = 50m });

        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ExpectedBalance == 100m && s.Difference == -50m &&
            s.ReconciliationStatus == CashReconciliationStatus.Pending)), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment &&
            t.Amount == 50m &&
            t.Notes == "Faltante" &&
            t.CashShiftId == shift.Id), It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(-50m, result.Difference);
        Assert.Equal(CashReconciliationStatus.Pending.ToString(), result.ReconciliationStatus);
    }

    [Fact]
    public async Task EndShift_ComputesExpectedBalanceFromTransactions()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId, openingBalance: 100m);
        var transactions = new List<CashTransaction>
        {
            new() { Type = CashTransactionType.Sale, Amount = 50m },
            new() { Type = CashTransactionType.PayIn, Amount = 30m },
            new() { Type = CashTransactionType.Withdrawal, Amount = 20m },
            new() { Type = CashTransactionType.Void, Amount = 10m }
        };

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactions);

        var result = await service.EndShiftAsync(cashierId, new EndShiftRequest { ClosingBalance = 150m });

        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ExpectedBalance == 150m && s.Difference == 0m)), Times.Once);
        Assert.Equal(150m, result.ExpectedBalance);
    }

    [Fact]
    public async Task EndShift_ConcurrencyRace_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.EndShiftAsync(cashierId, new EndShiftRequest { ClosingBalance = 100m }));

        Assert.Equal("El turno fue cerrado o modificado por otra operación", ex.Message);
    }

    // ── PayInAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task PayIn_WithNoOpenShift_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CashShift?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PayInAsync(Guid.NewGuid(), new PayInRequest { Amount = 50m }));

        Assert.Equal("No tienes un turno abierto", ex.Message);
    }

    [Fact]
    public async Task PayIn_WithNonPositiveAmount_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var cashierId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildOpenShift(cashierId));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PayInAsync(cashierId, new PayInRequest { Amount = 0m }));

        Assert.Equal("El monto debe ser mayor a cero", ex.Message);
    }

    [Fact]
    public async Task PayIn_Success_AddsTransactionAndIncreasesExpectedBalance()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId, openingBalance: 100m);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var result = await service.PayInAsync(cashierId, new PayInRequest { Amount = 50m, Notes = "deposito" });

        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.PayIn &&
            t.Amount == 50m &&
            t.CashShiftId == shift.Id), It.IsAny<CancellationToken>()), Times.Once);
        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ExpectedBalance == 150m)), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(CashTransactionType.PayIn.ToString(), result.Type);
        Assert.Equal(50m, result.Amount);
    }

    [Fact]
    public async Task PayIn_ConcurrencyRace_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.PayInAsync(cashierId, new PayInRequest { Amount = 50m }));

        Assert.Equal("El turno fue cerrado o modificado por otra operación", ex.Message);
    }

    // ── PayOutAsync ─────────────────────────────────────────────────

    [Fact]
    public async Task PayOut_WithNoOpenShift_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CashShift?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PayOutAsync(Guid.NewGuid(), new PayOutRequest { Amount = 50m }));

        Assert.Equal("No tienes un turno abierto", ex.Message);
    }

    [Fact]
    public async Task PayOut_WithNonPositiveAmount_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var cashierId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildOpenShift(cashierId));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PayOutAsync(cashierId, new PayOutRequest { Amount = -5m }));

        Assert.Equal("El monto debe ser mayor a cero", ex.Message);
    }

    [Fact]
    public async Task PayOut_Success_AddsTransactionAndDecreasesExpectedBalance()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId, openingBalance: 100m);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var result = await service.PayOutAsync(cashierId, new PayOutRequest { Amount = 30m, Notes = "retiro" });

        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.Withdrawal &&
            t.Amount == 30m &&
            t.CashShiftId == shift.Id), It.IsAny<CancellationToken>()), Times.Once);
        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ExpectedBalance == 70m)), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(CashTransactionType.Withdrawal.ToString(), result.Type);
        Assert.Equal(30m, result.Amount);
    }

    [Fact]
    public async Task PayOut_ConcurrencyRace_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildOpenShift(cashierId);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.PayOutAsync(cashierId, new PayOutRequest { Amount = 30m }));

        Assert.Equal("El turno fue cerrado o modificado por otra operación", ex.Message);
    }

    // ── RecordSaleAsync ─────────────────────────────────────────────

    [Fact]
    public async Task RecordSale_WithNoOpenShift_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CashShift?)null);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.RecordSaleAsync(Guid.NewGuid(), Guid.NewGuid(), 30m));

        Assert.Equal("No hay turno de caja abierto", ex.Message);
    }

    // ── RecordVoidAsync ─────────────────────────────────────────────

    [Fact]
    public async Task RecordVoid_WithNoOriginatingShift_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);

        cashShiftRepository
            .Setup(r => r.GetBySaleReferenceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CashShift?)null);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.RecordVoidAsync(Guid.NewGuid(), 30m));

        Assert.Equal("No se encontró el turno que registró la venta", ex.Message);
    }

    [Fact]
    public async Task RecordVoid_WhenOriginatingShiftOpen_BooksVoidOnThatShift()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        var originatingShift = BuildOpenShift(cashierId, openingBalance: 100m);

        cashShiftRepository
            .Setup(r => r.GetBySaleReferenceAsync(saleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(originatingShift);

        await service.RecordVoidAsync(saleId, 30m);

        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.Void &&
            t.Amount == 30m &&
            t.CashShiftId == originatingShift.Id &&
            t.ReferenceType == "Sale" &&
            t.ReferenceId == saleId), It.IsAny<CancellationToken>()), Times.Once);
        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ExpectedBalance == 70m && s.Id == originatingShift.Id)), Times.Once);
    }

    [Fact]
    public async Task RecordVoid_WhenOriginatingShiftClosedAndCurrentOpen_AbsorbsVoidOnCurrentShift()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        var originatingShift = BuildOpenShift(cashierId, openingBalance: 100m);
        originatingShift.Status = CashShiftStatus.Closed;
        var currentShift = BuildOpenShift(cashierId, openingBalance: 100m);

        cashShiftRepository
            .Setup(r => r.GetBySaleReferenceAsync(saleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(originatingShift);
        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currentShift);

        await service.RecordVoidAsync(saleId, 30m);

        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.Void &&
            t.Amount == 30m &&
            t.CashShiftId == currentShift.Id &&
            t.ReferenceId == saleId), It.IsAny<CancellationToken>()), Times.Once);
        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ExpectedBalance == 70m && s.Id == currentShift.Id)), Times.Once);
    }

    [Fact]
    public async Task RecordVoid_WhenOriginatingShiftClosedAndNoCurrentOpen_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        var originatingShift = BuildOpenShift(cashierId, openingBalance: 100m);
        originatingShift.Status = CashShiftStatus.Closed;

        cashShiftRepository
            .Setup(r => r.GetBySaleReferenceAsync(saleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(originatingShift);
        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((CashShift?)null);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.RecordVoidAsync(saleId, 30m));

        Assert.Equal("No hay turno de caja abierto", ex.Message);
    }

    // ── ApproveAsync ────────────────────────────────────────────────

    private static CashShift BuildClosedPendingShift(Guid cashierId, decimal openingBalance = 100m)
    {
        var shift = BuildOpenShift(cashierId, openingBalance);
        shift.Status = CashShiftStatus.Closed;
        shift.ReconciliationStatus = CashReconciliationStatus.Pending;
        shift.ClosedAt = DateTime.UtcNow;
        shift.ClosingBalance = openingBalance + 10m;
        shift.Difference = 10m;
        return shift;
    }

    [Fact]
    public async Task Approve_Success_MarksApprovedAndReturnsSummary()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var shift = BuildClosedPendingShift(cashierId);

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        shift.Cashier = new User { FullName = "Maria Perez" };

        var result = await service.ApproveAsync(shift.Id, shift.StoreId, approverId);

        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ReconciliationStatus == CashReconciliationStatus.Approved &&
            s.ApprovedByUserId == approverId &&
            s.ApprovedAt != null)), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(CashReconciliationStatus.Approved.ToString(), result.ReconciliationStatus);
        Assert.Equal(approverId, result.ApprovedByUserId);
        Assert.NotNull(result.ApprovedAt);
        Assert.Equal("Maria Perez", result.CashierName);
        Assert.Equal(10m, result.Difference);
    }

    [Fact]
    public async Task Approve_WhenNotPending_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var shift = BuildClosedPendingShift(Guid.NewGuid());
        shift.ReconciliationStatus = CashReconciliationStatus.Approved;

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApproveAsync(shift.Id, shift.StoreId, Guid.NewGuid()));

        Assert.Equal("El turno ya fue reconciliado", ex.Message);
    }

    [Fact]
    public async Task Approve_WhenApproverIsCashier_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildClosedPendingShift(cashierId);

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.ApproveAsync(shift.Id, shift.StoreId, cashierId));

        Assert.Equal("No puedes reconciliar tu propio turno", ex.Message);
    }

    [Fact]
    public async Task Approve_WhenSeparationDisabled_SelfApprovalSucceeds()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out var unitOfWork, out var settingsService);
        var cashierId = Guid.NewGuid();
        var shift = BuildClosedPendingShift(cashierId);

        settingsService
            .Setup(s => s.GetOrEnsureAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSettingsDto
            {
                StoreId = shift.StoreId,
                RequireIndependentApprover = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var result = await service.ApproveAsync(shift.Id, shift.StoreId, cashierId);

        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ReconciliationStatus == CashReconciliationStatus.Approved &&
            s.ApprovedByUserId == cashierId)), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(CashReconciliationStatus.Approved.ToString(), result.ReconciliationStatus);
    }

    [Fact]
    public async Task Approve_WhenSettingsReadFails_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out var settingsService);
        var shift = BuildClosedPendingShift(Guid.NewGuid());

        settingsService
            .Setup(s => s.GetOrEnsureAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Error.NotFound());
        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApproveAsync(shift.Id, shift.StoreId, Guid.NewGuid()));

        Assert.Equal("No se pudieron leer los settings de la tienda", ex.Message);
    }

    [Fact]
    public async Task Approve_WhenShiftNotClosed_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var shift = BuildOpenShift(Guid.NewGuid());

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApproveAsync(shift.Id, shift.StoreId, Guid.NewGuid()));

        Assert.Equal("El turno no está cerrado", ex.Message);
    }

    [Fact]
    public async Task Approve_WhenShiftNotFound_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CashShift?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApproveAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal("Turno no encontrado", ex.Message);
    }

    [Fact]
    public async Task Approve_ConcurrencyRace_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out var unitOfWork, out _);
        var shift = BuildClosedPendingShift(Guid.NewGuid());

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.ApproveAsync(shift.Id, shift.StoreId, Guid.NewGuid()));

        Assert.Equal("El turno fue modificado por otra operación", ex.Message);
    }

    [Fact]
    public async Task Approve_WhenShiftFromAnotherStore_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var shift = BuildClosedPendingShift(Guid.NewGuid());

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApproveAsync(shift.Id, Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal("Turno no encontrado", ex.Message);
    }

    // ── AdjustAsync ─────────────────────────────────────────────────

    [Fact]
    public async Task Adjust_SobranteToFaltante_AddsInverseAndNewAdjustmentTransactions()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork, out _);
        var cashierId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var shift = BuildClosedPendingShift(cashierId);
        shift.ClosingBalance = 110m;
        shift.Difference = 10m;
        var originalAdjustment = new CashTransaction
        {
            Id = Guid.NewGuid(),
            CashShiftId = shift.Id,
            Type = CashTransactionType.ClosingAdjustment,
            Amount = 10m,
            CreatedAt = DateTime.UtcNow.AddMinutes(-5),
            Notes = "Sobrante"
        };

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([originalAdjustment]);

        var result = await service.AdjustAsync(shift.Id, shift.StoreId, managerId, new AdjustShiftRequest { NewClosingBalance = 95m, Note = "conteo físico" });

        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment &&
            t.Amount == -10m &&
            t.Notes == "Reversión de ajuste de cierre (Sobrante)" &&
            t.CashShiftId == shift.Id), It.IsAny<CancellationToken>()), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment &&
            t.Amount == 5m &&
            t.Notes!.StartsWith("Faltante")), It.IsAny<CancellationToken>()), Times.Once);
        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ClosingBalance == 95m &&
            s.Difference == -5m &&
            s.ReconciliationStatus == CashReconciliationStatus.Pending &&
            s.AdjustedByUserId == managerId &&
            s.AdjustedAt != null)), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(-5m, result.Difference);
        Assert.Equal(managerId, result.AdjustedByUserId);
        Assert.NotNull(result.AdjustedAt);
        Assert.Equal("conteo físico", result.AdjustmentNote);
    }

    [Fact]
    public async Task Adjust_ToExactExpectedBalance_AddsOnlyInverseTransaction()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var shift = BuildClosedPendingShift(cashierId);
        shift.ExpectedBalance = 100m;
        shift.ClosingBalance = 110m;
        shift.Difference = 10m;
        var originalAdjustment = new CashTransaction
        {
            Id = Guid.NewGuid(),
            CashShiftId = shift.Id,
            Type = CashTransactionType.ClosingAdjustment,
            Amount = 10m,
            CreatedAt = DateTime.UtcNow.AddMinutes(-5),
            Notes = "Sobrante"
        };

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([originalAdjustment]);

        var result = await service.AdjustAsync(shift.Id, shift.StoreId, managerId, new AdjustShiftRequest { NewClosingBalance = 100m });

        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment &&
            t.Amount == -10m), It.IsAny<CancellationToken>()), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Amount > 0), It.IsAny<CancellationToken>()), Times.Never);
        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.ClosingBalance == 100m &&
            s.Difference == 0m &&
            s.ReconciliationStatus == CashReconciliationStatus.Pending)), Times.Once);

        Assert.Equal(0m, result.Difference);
    }

    [Fact]
    public async Task Adjust_WhenCallerIsCashier_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var cashierId = Guid.NewGuid();
        var shift = BuildClosedPendingShift(cashierId);

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.AdjustAsync(shift.Id, shift.StoreId, cashierId, new AdjustShiftRequest { NewClosingBalance = 95m }));

        Assert.Equal("No puedes reconciliar tu propio turno", ex.Message);
    }

    [Fact]
    public async Task Adjust_WhenSeparationDisabled_SelfAdjustmentSucceeds()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork, out var settingsService);
        var cashierId = Guid.NewGuid();
        var shift = BuildClosedPendingShift(cashierId);

        settingsService
            .Setup(s => s.GetOrEnsureAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSettingsDto
            {
                StoreId = shift.StoreId,
                RequireIndependentApprover = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await service.AdjustAsync(shift.Id, shift.StoreId, cashierId, new AdjustShiftRequest { NewClosingBalance = 95m });

        cashShiftRepository.Verify(r => r.Update(It.Is<CashShift>(s =>
            s.AdjustedByUserId == cashierId &&
            s.AdjustedAt != null)), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(cashierId, result.AdjustedByUserId);
        Assert.NotNull(result.AdjustedAt);
    }

    [Fact]
    public async Task Adjust_NegativeNewClosingBalance_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var shift = BuildClosedPendingShift(Guid.NewGuid());

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.AdjustAsync(shift.Id, shift.StoreId, Guid.NewGuid(), new AdjustShiftRequest { NewClosingBalance = -1m }));

        Assert.Equal("El monto de cierre no puede ser negativo", ex.Message);
    }

    [Fact]
    public async Task Adjust_WhenNotPending_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var shift = BuildClosedPendingShift(Guid.NewGuid());
        shift.ReconciliationStatus = CashReconciliationStatus.Approved;

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AdjustAsync(shift.Id, shift.StoreId, Guid.NewGuid(), new AdjustShiftRequest { NewClosingBalance = 95m }));

        Assert.Equal("El turno ya fue reconciliado", ex.Message);
    }

    [Fact]
    public async Task Adjust_ConcurrencyRace_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork, out _);
        var shift = BuildClosedPendingShift(Guid.NewGuid());

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);
        cashTransactionRepository
            .Setup(r => r.GetByShiftAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.AdjustAsync(shift.Id, shift.StoreId, Guid.NewGuid(), new AdjustShiftRequest { NewClosingBalance = 95m }));

        Assert.Equal("El turno fue modificado por otra operación", ex.Message);
    }

    [Fact]
    public async Task Adjust_WhenShiftFromAnotherStore_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var shift = BuildClosedPendingShift(Guid.NewGuid());

        cashShiftRepository
            .Setup(r => r.GetByIdWithCashierAsync(shift.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(shift);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AdjustAsync(shift.Id, Guid.NewGuid(), Guid.NewGuid(), new AdjustShiftRequest { NewClosingBalance = 95m }));

        Assert.Equal("Turno no encontrado", ex.Message);
    }

    // ── GetShiftsAsync ──────────────────────────────────────────────

    [Fact]
    public async Task GetShifts_WithPageZero_ClampsToPageOne()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var storeId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetShiftsByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await service.GetShiftsAsync(storeId, new ShiftQueryParameters { Page = 0, PageSize = 20 });

        cashShiftRepository.Verify(r => r.GetShiftsByStoreAsync(storeId, 1, 20, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetShifts_WithPageSizeOver100_ClampsToOneHundred()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var storeId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetShiftsByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await service.GetShiftsAsync(storeId, new ShiftQueryParameters { Page = 2, PageSize = 999 });

        cashShiftRepository.Verify(r => r.GetShiftsByStoreAsync(storeId, 2, 100, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetShifts_WithPageSizeZero_ClampsToOne()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var storeId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetShiftsByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await service.GetShiftsAsync(storeId, new ShiftQueryParameters { Page = 1, PageSize = 0 });

        cashShiftRepository.Verify(r => r.GetShiftsByStoreAsync(storeId, 1, 1, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetShifts_ReturnsPagedResponse()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var storeId = Guid.NewGuid();
        var shiftA = BuildOpenShift(Guid.NewGuid());
        shiftA.Cashier = new User { FullName = "Ana" };
        var shiftB = BuildOpenShift(Guid.NewGuid());

        cashShiftRepository
            .Setup(r => r.GetShiftsByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([shiftA, shiftB]);
        cashShiftRepository
            .Setup(r => r.GetShiftCountByStoreAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        var result = await service.GetShiftsAsync(storeId, new ShiftQueryParameters { Page = 1, PageSize = 20 });

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal("Ana", result.Items[0].CashierName);
    }

    // Store-local day bounds (task storelocal-bounds-siblings): the shift
    // history applies the same convention as the sales-history date filter —
    // with a configured store timezone the picked Desde/Hasta dates are
    // store-local wall clock, and the repository receives the resolved UTC
    // instants (the repository owns no day semantics).
    [Fact]
    public async Task GetShifts_WithStoreTimezone_PassesStoreLocalDayInstantsToRepository()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out var settingsService);
        var storeId = Guid.NewGuid();

        settingsService
            .Setup(s => s.GetAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSettingsDto
            {
                StoreId = storeId,
                Timezone = "America/Argentina/Buenos_Aires", // fixed UTC-3, no DST
            });
        cashShiftRepository
            .Setup(r => r.GetShiftsByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // 2026-03-05 as a date-picker value is the store-local day: its bounds
        // are 03:00 UTC (00:00 local) through 2026-03-06 03:00 UTC.
        await service.GetShiftsAsync(storeId, new ShiftQueryParameters
        {
            From = new DateTime(2026, 3, 5),
            To = new DateTime(2026, 3, 5),
        });

        cashShiftRepository.Verify(
            r => r.GetShiftsByStoreAsync(
                storeId, 1, 20, null,
                new DateTime(2026, 3, 5, 3, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 3, 6, 3, 0, 0, DateTimeKind.Utc),
                It.IsAny<CancellationToken>()),
            Times.Once);
        cashShiftRepository.Verify(
            r => r.GetShiftCountByStoreAsync(
                storeId, null,
                new DateTime(2026, 3, 5, 3, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 3, 6, 3, 0, 0, DateTimeKind.Utc),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetShifts_WithoutStoreTimezone_KeepsLegacyUtcDayExpansion()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out var settingsService);
        var storeId = Guid.NewGuid();

        settingsService
            .Setup(s => s.GetAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettingsDto?)null);
        cashShiftRepository
            .Setup(r => r.GetShiftsByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await service.GetShiftsAsync(storeId, new ShiftQueryParameters
        {
            From = new DateTime(2026, 3, 5),
            To = new DateTime(2026, 3, 5),
        });

        cashShiftRepository.Verify(
            r => r.GetShiftsByStoreAsync(
                storeId, 1, 20, null,
                new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 3, 6, 0, 0, 0, DateTimeKind.Utc),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ── GetPendingReconciliationAsync ───────────────────────────────

    [Fact]
    public async Task GetPendingReconciliation_ReturnsOnlyClosedPendingShiftsOfStore()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var storeId = Guid.NewGuid();
        var shiftA = BuildOpenShift(Guid.NewGuid());
        shiftA.Status = CashShiftStatus.Closed;
        shiftA.ReconciliationStatus = CashReconciliationStatus.Pending;
        shiftA.Cashier = new User { FullName = "Ana" };
        var shiftB = BuildOpenShift(Guid.NewGuid());
        shiftB.Status = CashShiftStatus.Closed;
        shiftB.ReconciliationStatus = CashReconciliationStatus.Pending;
        shiftB.Cashier = new User { FullName = "Luis" };

        cashShiftRepository
            .Setup(r => r.GetPendingReconciliationByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([shiftA, shiftB]);
        cashShiftRepository
            .Setup(r => r.GetPendingReconciliationCountByStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        var result = await service.GetPendingReconciliationAsync(storeId, new ShiftQueryParameters { Page = 1, PageSize = 20 });

        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, i =>
        {
            Assert.Equal(CashShiftStatus.Closed.ToString(), i.Status);
            Assert.Equal(CashReconciliationStatus.Pending.ToString(), i.ReconciliationStatus);
        });
        Assert.Equal("Ana", result.Items[0].CashierName);
        Assert.Equal("Luis", result.Items[1].CashierName);

        cashShiftRepository.Verify(r => r.GetPendingReconciliationByStoreAsync(storeId, 1, 20, It.IsAny<CancellationToken>()), Times.Once);
        cashShiftRepository.Verify(r => r.GetPendingReconciliationCountByStoreAsync(storeId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPendingReconciliation_WithInvalidPageAndPageSize_ClampsValues()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _, out _);
        var storeId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetPendingReconciliationByStoreAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        cashShiftRepository
            .Setup(r => r.GetPendingReconciliationCountByStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var result = await service.GetPendingReconciliationAsync(storeId, new ShiftQueryParameters { Page = -1, PageSize = 500 });

        Assert.Empty(result.Items);
        Assert.Equal(1, result.Page);
        Assert.Equal(100, result.PageSize);
        Assert.Equal(0, result.TotalCount);

        cashShiftRepository.Verify(r => r.GetPendingReconciliationByStoreAsync(storeId, 1, 100, It.IsAny<CancellationToken>()), Times.Once);
    }
}
