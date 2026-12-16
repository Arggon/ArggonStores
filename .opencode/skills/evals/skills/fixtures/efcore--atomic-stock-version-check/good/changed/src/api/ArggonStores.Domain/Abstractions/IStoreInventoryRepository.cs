Task<bool> TryDeductStockIfVersionMatchesAsync(Guid storeId, Guid productId, decimal quantity, byte[] expectedRowVersion, CancellationToken cancellationToken = default);
