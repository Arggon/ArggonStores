return await _context.EcommerceOrders
    .IgnoreQueryFilters()
    .Include(o => o.Items)
    .Include(o => o.PaymentTransactions)
    .Where(o => o.CustomerId == customerId)
    .OrderByDescending(o => o.CreatedAt)
    .ToListAsync(cancellationToken);
