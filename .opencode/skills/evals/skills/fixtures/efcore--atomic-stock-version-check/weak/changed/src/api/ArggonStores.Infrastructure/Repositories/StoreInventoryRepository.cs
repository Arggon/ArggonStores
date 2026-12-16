public async Task<bool> TryDeductStockIfVersionMatchesAsync(Guid storeId, Guid productId, decimal quantity, byte[] expectedRowVersion, CancellationToken cancellationToken = default)
{
    var row = await _context.StoreInventories.IgnoreQueryFilters().FirstOrDefaultAsync(si => si.ProductId == productId, cancellationToken);
    if (row == null) return false;
    row.SetStock(row.Stock - quantity, row.MinStock);
    await _context.SaveChangesAsync(cancellationToken);
    return true;
}
