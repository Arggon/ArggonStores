[HttpGet("low-stock")]
public async Task<ActionResult<PaginatedResponse<LowStockAlertResponse>>> GetLowStock() => Ok(await _productService.GetLowStockAsync());
