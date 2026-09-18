using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ErrorOr;

namespace ArggonStores.Application.Stores;

public class StoreProductPriceService : IStoreProductPriceService
{
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IProductRepository _productRepository;
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IStockVersionService _stockVersionService;

    public StoreProductPriceService(
        IStoreProductPriceRepository storeProductPriceRepository,
        IStoreRepository storeRepository,
        IProductRepository productRepository,
        IStoreProductRepository storeProductRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IStoreProductPriceResolver priceResolver,
        IStockVersionService stockVersionService)
    {
        _storeProductPriceRepository = storeProductPriceRepository;
        _storeRepository = storeRepository;
        _productRepository = productRepository;
        _storeProductRepository = storeProductRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _priceResolver = priceResolver;
        _stockVersionService = stockVersionService;
    }

    public async Task<StoreProductPrice?> GetStoreProductPriceAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);
    }

    // Typed result errors (task-migrate-storescontroller-to-typed-result-errors):
    // known failures are coded Error.Validation entries keeping today's 400 status
    // and business copy, mapped by ErrorHttpMapper instead of catch-and-echo.
    // "Store.NotFound"/"Product.NotFound" deliberately stay Validation (400) — the
    // previous contract for this endpoint — rather than Error.NotFound (404).
    public async Task<ErrorOr<StoreProductPrice>> UpdateStoreProductPriceAsync(
        Guid storeId,
        Guid productId,
        decimal price,
        Guid? changedByUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (price <= 0)
            return Error.Validation("StoreProductPrice.Invalid", "Price must be greater than zero.");

        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            return Error.Validation("Store.NotFound", "Store not found.");

        var product = await _productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null)
            return Error.Validation("Product.NotFound", "Product not found.");

        var storeProduct = await _storeProductRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);
        if (storeProduct is null || !storeProduct.IsActive)
            return Error.Validation("Store.ProductNotLinked", "Product is not linked to this store.");

        var now = DateTime.UtcNow;

        var storePrice = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);

        if (storePrice is null)
        {
            storePrice = new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = productId,
                Price = price,
                UpdatedAt = now
            };
            await _storeProductPriceRepository.AddAsync(storePrice, cancellationToken);
        }
        else
        {
            storePrice.Price = price;
            storePrice.UpdatedAt = now;
            _storeProductPriceRepository.Update(storePrice);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _storeProductPriceRepository.AddPriceHistoryAsync(new ProductPriceHistory
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            StoreId = storeId,
            Price = price,
            ChangedAt = now,
            ChangedByUserId = changedByUserId
        }, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _priceResolver.InvalidatePriceCacheAsync(productId, storeId, cancellationToken);

        await _stockVersionService.BumpAsync(storeId, cancellationToken);

        return storePrice;
    }

    public async Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        var history = await _storeProductPriceRepository.GetPriceHistoryAsync(storeId, productId, cancellationToken);

        var allUsers = await _userRepository.GetAllAsync(cancellationToken);
        var userNames = allUsers.ToDictionary(u => u.Id, u => u.FullName);

        return history.Select(h => new PriceHistoryDto
        {
            Id = h.Id,
            ProductId = h.ProductId,
            StoreId = h.StoreId,
            Price = h.Price,
            ChangedAt = h.ChangedAt,
            ChangedByUserName = h.ChangedByUserId.HasValue
                ? userNames.GetValueOrDefault(h.ChangedByUserId.Value)
                : null
        }).ToList();
    }
}
