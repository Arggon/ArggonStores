using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ArggonStores.Tests.Services;

public class CashShiftServiceTests
{
    private static CashShiftService CreateService(
        out Mock<ICashShiftRepository> cashShiftRepository,
        out Mock<ICashTransactionRepository> cashTransactionRepository,
        out Mock<IUserRepository> userRepository,
        out Mock<IUnitOfWork> unitOfWork)
    {
        cashShiftRepository = new Mock<ICashShiftRepository>();
        cashTransactionRepository = new Mock<ICashTransactionRepository>();
        userRepository = new Mock<IUserRepository>();
        unitOfWork = new Mock<IUnitOfWork>();

        return new CashShiftService(
            cashShiftRepository.Object,
            cashTransactionRepository.Object,
            userRepository.Object,
            unitOfWork.Object);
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
    public async Task StartShift_NegativeOpeningBalance_ThrowsDomainValidationException()
    {
        var service = CreateService(out _, out _, out _, out _);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.StartShiftAsync(Guid.NewGuid(), Guid.NewGuid(), new StartShiftRequest { OpeningBalance = -1m }));

        Assert.Equal("El monto de apertura no puede ser negativo", ex.Message);
    }

    [Fact]
    public async Task StartShift_WhenAlreadyHasOpenShift_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
        var cashierId = Guid.NewGuid();

        cashShiftRepository
            .Setup(r => r.GetOpenShiftByCashierAsync(cashierId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildOpenShift(cashierId));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.StartShiftAsync(Guid.NewGuid(), cashierId, new StartShiftRequest { OpeningBalance = 100m }));

        Assert.Equal("Ya tienes un turno abierto", ex.Message);
    }

    [Fact]
    public async Task StartShift_Success_AddsShiftAndOpeningTransactionAndSaves()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out var userRepository, out var unitOfWork);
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

        Assert.Equal(addedShift.Id, result.Id);
        Assert.Equal("Open", result.Status);
        Assert.Equal("Maria Perez", result.CashierName);
    }

    [Fact]
    public async Task StartShift_RaceUniqueViolation_ThrowsDomainValidationException()
    {
        var service = CreateService(out _, out _, out _, out var unitOfWork);

        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("Save failed", new Exception("duplicate key value violates unique constraint")));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.StartShiftAsync(Guid.NewGuid(), Guid.NewGuid(), new StartShiftRequest { OpeningBalance = 100m }));

        Assert.Equal("Ya tienes un turno abierto", ex.Message);
    }

    // ── EndShiftAsync ───────────────────────────────────────────────

    [Fact]
    public async Task EndShift_WithNoOpenShift_ThrowsInvalidOperationException()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);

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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork);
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
            s.ExpectedBalance == 100m &&
            s.Difference == 0m &&
            s.ClosingBalance == 100m)), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(CashShiftStatus.Closed.ToString(), result.Status);
        Assert.Equal(0m, result.Difference);
    }

    [Fact]
    public async Task EndShift_OverBalance_AddsClosingAdjustmentWithSobrante()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _);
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
            s.ExpectedBalance == 100m && s.Difference == 50m)), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment &&
            t.Amount == 50m &&
            t.Notes == "Sobrante" &&
            t.CashShiftId == shift.Id), It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(50m, result.Difference);
    }

    [Fact]
    public async Task EndShift_ShortBalance_AddsClosingAdjustmentWithFaltante()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _);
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
            s.ExpectedBalance == 100m && s.Difference == -50m)), Times.Once);
        cashTransactionRepository.Verify(r => r.AddAsync(It.Is<CashTransaction>(t =>
            t.Type == CashTransactionType.ClosingAdjustment &&
            t.Amount == 50m &&
            t.Notes == "Faltante" &&
            t.CashShiftId == shift.Id), It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(-50m, result.Difference);
    }

    [Fact]
    public async Task EndShift_ComputesExpectedBalanceFromTransactions()
    {
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);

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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out var unitOfWork);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);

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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out var unitOfWork);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out var unitOfWork);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);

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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);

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
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out var cashTransactionRepository, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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

    // ── GetShiftsAsync ──────────────────────────────────────────────

    [Fact]
    public async Task GetShifts_WithPageZero_ClampsToPageOne()
    {
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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
        var service = CreateService(out var cashShiftRepository, out _, out _, out _);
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
}
