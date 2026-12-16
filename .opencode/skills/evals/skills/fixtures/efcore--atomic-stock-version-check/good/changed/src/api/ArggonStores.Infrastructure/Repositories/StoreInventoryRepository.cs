public virtual async Task<bool> TryDeductStockIfVersionMatchesAsync(Guid storeId, Guid productId, decimal quantity, byte[] expectedRowVersion, CancellationToken cancellationToken = default)
{
    if (quantity <= 0) throw new DomainValidationException("Quantity must be greater than zero.");
    var newRowVersion = Guid.NewGuid().ToByteArray();
    var affected = await _context.StoreInventories
        .Where(si => si.StoreId == storeId && si.ProductId == productId && si.Stock >= quantity && si.RowVersion == expectedRowVersion)
        .ExecuteUpdateAsync(setters => setters.SetProperty(si => si.Stock, si => si.Stock - quantity).SetProperty(si => si.RowVersion, _ => newRowVersion), cancellationToken);
    return affected == 1;
}
