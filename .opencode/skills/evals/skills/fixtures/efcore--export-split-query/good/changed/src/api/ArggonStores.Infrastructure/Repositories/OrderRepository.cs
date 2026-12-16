return await _context.EcommerceOrders
    .AsNoTracking()
    .Include(o => o.Items)
    .Include(o => o.PaymentTransactions)
    .AsSplitQuery()
    .Where(o => o.CustomerId == customerId)
    .OrderByDescending(o => o.CreatedAt)
    .ToListAsync(cancellationToken);
