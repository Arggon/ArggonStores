using System.Security.Claims;
using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/sales")]
[Authorize]
public class SalesController : ControllerBase
{
    private readonly SaleService _saleService;

    public SalesController(SaleService saleService)
    {
        _saleService = saleService;
    }

    [HttpPost]
    public async Task<ActionResult<SaleResponse>> CreateSale([FromBody] CreateSaleRequest request)
    {
        if (request.Items.Count == 0)
        {
            return BadRequest("At least one item is required.");
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var cashierId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await _saleService.CreateSaleAsync(request, cashierId);
            if (result is null)
            {
                return BadRequest();
            }

            if (!result.Created)
            {
                return Ok(result.Sale);
            }

            return CreatedAtAction(nameof(GetSaleById), new { id = result.Sale.Id }, result.Sale);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<PaginatedResponse<SaleResponse>>> GetSales(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null)
    {
        var result = await _saleService.GetSalesAsync(search, page, pageSize, fromDate, toDate);
        return Ok(result);
    }

    [HttpGet("stats")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<SalesStatsResponse>> GetStats()
    {
        var stats = await _saleService.GetSalesStatsAsync();
        return Ok(stats);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleById(Guid id)
    {
        var sale = await _saleService.GetSaleByIdAsync(id);
        if (sale is null)
        {
            return NotFound();
        }

        return Ok(sale);
    }

    [HttpGet("by-external-id/{externalId:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleByExternalId(Guid externalId)
    {
        var sale = await _saleService.GetSaleByExternalIdAsync(externalId);
        if (sale is null)
        {
            return NotFound();
        }

        return Ok(sale);
    }
}
