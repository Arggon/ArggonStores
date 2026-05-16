using System.Security.Claims;
using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/sales")]
[Authorize]
public class SalesController : ControllerBase
{
    private readonly SaleService _saleService;
    private readonly PaymentService _paymentService;
    private readonly PosDbContext _context;
    private readonly ILogger<SalesController> _logger;

    public SalesController(SaleService saleService, PaymentService paymentService, PosDbContext context, ILogger<SalesController> logger)
    {
        _saleService = saleService;
        _paymentService = paymentService;
        _context = context;
        _logger = logger;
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

        var user = await _context.Users.FindAsync(cashierId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        try
        {
            var result = await _saleService.CreateSaleAsync(user.StoreId.Value, request, cashierId);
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
        if (!await _context.Stores.AnyAsync())
        {
            var legacyResult = await _saleService.GetSalesAsync(search, page, pageSize, fromDate, toDate);
            return Ok(legacyResult);
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        var result = await _saleService.GetSalesAsync(search, page, pageSize, fromDate, toDate, user.StoreId);
        return Ok(result);
    }

    [HttpGet("stats")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<SalesStatsResponse>> GetStats()
    {
        if (!await _context.Stores.AnyAsync())
        {
            var legacyStats = await _saleService.GetSalesStatsAsync();
            return Ok(legacyStats);
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        var stats = await _saleService.GetSalesStatsAsync(user.StoreId);
        return Ok(stats);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleById(Guid id)
    {
        if (!await _context.Stores.AnyAsync())
        {
            var legacySale = await _saleService.GetSaleByIdAsync(id);
            if (legacySale is null)
            {
                return NotFound();
            }

            return Ok(legacySale);
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        var sale = await _saleService.GetSaleByIdAsync(id);
        if (sale is null)
        {
            return NotFound();
        }

        var saleStoreId = await _context.Sales
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => s.StoreId)
            .SingleOrDefaultAsync();

        if (saleStoreId != user.StoreId.Value)
        {
            return NotFound();
        }

        return Ok(sale);
    }

    [HttpGet("by-external-id/{externalId:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleByExternalId(Guid externalId)
    {
        if (!await _context.Stores.AnyAsync())
        {
            var legacySale = await _saleService.GetSaleByExternalIdAsync(externalId);
            if (legacySale is null)
            {
                return NotFound();
            }

            return Ok(legacySale);
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        var sale = await _saleService.GetSaleByExternalIdAsync(externalId);
        if (sale is null)
        {
            return NotFound();
        }

        var saleStoreId = await _context.Sales
            .AsNoTracking()
            .Where(s => s.ExternalId == externalId)
            .Select(s => s.StoreId)
            .SingleOrDefaultAsync();

        if (saleStoreId != user.StoreId.Value)
        {
            return NotFound();
        }

        return Ok(sale);
    }

    [HttpPost("{id:guid}/void")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<SaleResponse>> VoidSale(Guid id)
    {
        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        var sale = await _context.Sales
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new { s.StoreId })
            .FirstOrDefaultAsync();

        if (sale is null || sale.StoreId != user.StoreId.Value)
        {
            return NotFound();
        }

        try
        {
            var result = await _saleService.VoidSaleAsync(id, userId);
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("payment-preference")]
    [Authorize]
    public async Task<ActionResult<PosPaymentPreferenceResponse>> CreatePaymentPreference([FromBody] PosPaymentPreferenceRequest request)
    {
        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var cashierId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(cashierId);
        if (user is null)
        {
            return Unauthorized();
        }

        try
        {
            var (initPoint, preferenceId) = await _paymentService.CreatePosPaymentPreferenceAsync(
                request.Amount,
                request.ExternalReference ?? Guid.NewGuid().ToString(),
                cashierId
            );

            return Ok(new PosPaymentPreferenceResponse
            {
                InitPoint = initPoint,
                PreferenceId = preferenceId,
                PublicKey = _paymentService.GetPublicKey()
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Error creating POS payment preference for user {UserId}", cashierId);
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("mercadopago-config")]
    [AllowAnonymous]
    public ActionResult<MercadoPagoConfigResponse> GetMercadoPagoConfig()
    {
        return Ok(new MercadoPagoConfigResponse
        {
            PublicKey = _paymentService.GetPublicKey()
        });
    }

}
