using ArggonStores.Application.Common;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Services;

public class StoreSettingsServiceTests
{
    private static StoreSettingsService CreateService(
        out Mock<IStoreSettingsRepository> repository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IDbExceptionInspector> inspector)
    {
        repository = new Mock<IStoreSettingsRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        inspector = new Mock<IDbExceptionInspector>();

        return new StoreSettingsService(
            repository.Object,
            unitOfWork.Object,
            inspector.Object,
            NullLogger<StoreSettingsService>.Instance);
    }

    [Fact]
    public async Task GetOrEnsure_WhenMissing_CreatesWithDefaultsAndReturnsDto()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();

        StoreSettings? added = null;
        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null);
        repository
            .Setup(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()))
            .Callback<StoreSettings, CancellationToken>((s, _) => added = s)
            .Returns(Task.CompletedTask);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.NotNull(added);
        Assert.Equal(storeId, added.StoreId);
        Assert.True(added.RequireIndependentApprover);
        Assert.True(result.Value.RequireIndependentApprover);
        repository.Verify(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetOrEnsure_WhenExists_ReturnsExisting()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);
        existing.UpdateRequireIndependentApprover(false);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.False(result.Value.RequireIndependentApprover);
        repository.Verify(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetOrEnsure_WhenUniqueViolation_ReturnsExistingRow()
    {
        var service = CreateService(out var repository, out var unitOfWork, out var inspector);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .SetupSequence(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null)
            .ReturnsAsync(existing);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("Save failed"));
        inspector
            .Setup(i => i.IsUniqueViolation(It.IsAny<DbUpdateException>()))
            .Returns(true);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.Equal(existing.StoreId, result.Value.StoreId);
        Assert.True(result.Value.RequireIndependentApprover);
    }

    [Fact]
    public async Task GetOrEnsure_WhenForeignKeyViolation_ReturnsNotFound()
    {
        var service = CreateService(out var repository, out var unitOfWork, out var inspector);
        var storeId = Guid.NewGuid();

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("Save failed"));
        inspector
            .Setup(i => i.IsForeignKeyViolation(It.IsAny<DbUpdateException>()))
            .Returns(true);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Update_WhenSettingsMissing_ReturnsNotFound()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = false });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Update_PersistsChangedValue()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = false });

        Assert.False(result.IsError);
        Assert.False(existing.RequireIndependentApprover);
        Assert.False(result.Value.RequireIndependentApprover);
        repository.Verify(r => r.Update(existing), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_WhenConcurrencyConflict_ReturnsConflict()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = false });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
    }
}
