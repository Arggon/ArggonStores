using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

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

    public async Task<StoreProductPrice?> GetStoreProductPriceAsync(Guid storeId, Guid productId)
    {
        return await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId);
    }

    public async Task<StoreProductPrice> UpdateStoreProductPriceAsync(
        Guid storeId,
        Guid productId,
        decimal price,
        Guid? changedByUserId = null)
    {
        if (price <= 0)
            throw new DomainValidationException("Price must be greater than zero.");

        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            throw new DomainValidationException("Store not found.");

        var product = await _productRepository.GetByIdAsync(productId);
        if (product is null)
            throw new DomainValidationException("Product not found.");

        var storeProduct = await _storeProductRepository.GetByStoreAndProductAsync(storeId, productId);
        if (storeProduct is null || !storeProduct.IsActive)
            throw new DomainValidationException("Product is not linked to this store.");

        var now = DateTime.UtcNow;

        var storePrice = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId);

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
            await _storeProductPriceRepository.AddAsync(storePrice);
        }
        else
        {
            storePrice.Price = price;
            storePrice.UpdatedAt = now;
            _storeProductPriceRepository.Update(storePrice);
        }

        await _unitOfWork.SaveChangesAsync();

        await _storeProductPriceRepository.AddPriceHistoryAsync(new ProductPriceHistory
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            StoreId = storeId,
            Price = price,
            ChangedAt = now,
            ChangedByUserId = changedByUserId
        });
        await _unitOfWork.SaveChangesAsync();

        await _priceResolver.InvalidatePriceCacheAsync(productId, storeId);

        await _stockVersionService.BumpAsync(storeId);

        return storePrice;
    }

    public async Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid storeId, Guid productId)
    {
        var history = await _storeProductPriceRepository.GetPriceHistoryAsync(storeId, productId);

        var allUsers = await _userRepository.GetAllAsync();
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
