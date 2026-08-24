using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Stores;

public class StoreSettingsService : IStoreSettingsService
{
    private readonly IStoreSettingsRepository _storeSettingsRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDbExceptionInspector _dbExceptionInspector;
    private readonly ILogger<StoreSettingsService> _logger;

    public StoreSettingsService(
        IStoreSettingsRepository storeSettingsRepository,
        IUnitOfWork unitOfWork,
        IDbExceptionInspector dbExceptionInspector,
        ILogger<StoreSettingsService> logger)
    {
        _storeSettingsRepository = storeSettingsRepository;
        _unitOfWork = unitOfWork;
        _dbExceptionInspector = dbExceptionInspector;
        _logger = logger;
    }

    public async Task<ErrorOr<StoreSettingsDto>> GetOrEnsureAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var settings = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
        if (settings != null)
            return ToDto(settings);

        var newSettings = new StoreSettings(Guid.NewGuid(), storeId);
        await _storeSettingsRepository.AddAsync(newSettings, cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
        {
            _logger.LogWarning(ex, "Unique violation while ensuring store settings for store {StoreId}", storeId);

            var existing = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
            if (existing != null)
                return ToDto(existing);

            return Error.Conflict(description: "No se pudieron inicializar los settings de la tienda. Intente nuevamente.");
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsForeignKeyViolation(ex))
        {
            _logger.LogWarning(ex, "Store {StoreId} does not exist while ensuring settings", storeId);
            return Error.NotFound();
        }

        return ToDto(newSettings);
    }

    public async Task<ErrorOr<StoreSettingsDto>> UpdateAsync(Guid storeId, UpdateStoreSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var ensureResult = await GetOrEnsureAsync(storeId, cancellationToken);
        if (ensureResult.IsError)
            return ensureResult.FirstError;

        var settings = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
        if (settings == null)
            return Error.NotFound(description: "No se encontraron los settings de la tienda.");

        settings.UpdateRequireIndependentApprover(request.RequireIndependentApprover);
        _storeSettingsRepository.Update(settings);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict(description: "Los settings fueron modificados por otra operación. Intente nuevamente.");
        }

        return ToDto(settings);
    }

    private static StoreSettingsDto ToDto(StoreSettings settings)
    {
        return new StoreSettingsDto
        {
            StoreId = settings.StoreId,
            RequireIndependentApprover = settings.RequireIndependentApprover,
            CreatedAt = settings.CreatedAt,
            UpdatedAt = settings.UpdatedAt
        };
    }
}
