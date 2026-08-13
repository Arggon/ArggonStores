using System.Security.Claims;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/sales")]
[Authorize]
public class SalesController : ControllerBase
{
    private readonly ISaleService _saleService;
    private readonly IPaymentService _paymentService;
    private readonly IUserRepository _userRepository;
    private readonly IReceiptService _receiptService;
    private readonly PosSettings _posSettings;
    private readonly ILogger<SalesController> _logger;

    public SalesController(
        ISaleService saleService,
        IPaymentService paymentService,
        IUserRepository userRepository,
        IReceiptService receiptService,
        PosSettings posSettings,
        ILogger<SalesController> logger)
    {
        _saleService = saleService;
        _paymentService = paymentService;
        _userRepository = userRepository;
        _receiptService = receiptService;
        _posSettings = posSettings;
        _logger = logger;
    }

    private async Task<Guid?> GetCurrentUserStoreIdAsync()
    {
        var userIdValue = User.FindFirstValue("UserId")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdValue is null || !Guid.TryParse(userIdValue, out var userId))
            return null;
        var user = await _userRepository.GetByIdAsync(userId);
        return user?.StoreId;
    }

    [HttpPost]
    public async Task<ActionResult<SaleResponse>> CreateSale([FromBody] CreateSaleRequest request)
    {
        if (request.Items.Count == 0)
        {
            return BadRequest("At least one item is required.");
        }

        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var cashierId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await _saleService.CreateSaleAsync(storeId.Value, request, cashierId);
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
        catch (DomainValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message == "The product stock was modified by another transaction. Please try again.")
        {
            return Conflict(ex.Message);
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
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();
        var result = await _saleService.GetSalesAsync(search, page, pageSize, fromDate, toDate, storeId);
        return Ok(result);
    }

    [HttpGet("stats")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<SalesStatsResponse>> GetStats()
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();
        var stats = await _saleService.GetSalesStatsAsync(storeId);
        return Ok(stats);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleById(Guid id)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var sale = await _saleService.GetSaleByIdAsync(id);
        if (sale is null)
        {
            return NotFound();
        }

        if (sale.StoreId != storeId)
            return NotFound();

        return Ok(sale);
    }

    [HttpGet("{id:guid}/receipt")]
    public async Task<ActionResult> GetReceiptPdf(Guid id)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var sale = await _saleService.GetSaleByIdAsync(id);
        if (sale is null)
            return NotFound();

        if (sale.StoreId != storeId)
            return NotFound();

        var pdf = await _receiptService.GenerateReceiptPdfAsync(id, storeId.Value);
        if (pdf.Length == 0)
            return NotFound();

        return File(pdf, "application/pdf", $"recibo-{sale.ReceiptNumber}.pdf");
    }

    [HttpPost("receipt-preview")]
    public async Task<ActionResult> PreviewReceiptPdf([FromBody] CreateSaleRequest request)
    {
        if (request.Items.Count == 0)
            return BadRequest("At least one item is required.");

        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var _))
            return Unauthorized();

        try
        {
            var cashierName = User.FindFirstValue("FullName") ?? "Unknown";
            var pdf = await _receiptService.GenerateReceiptPreviewPdfAsync(storeId.Value, request, cashierName);
            if (pdf.Length == 0)
                return BadRequest("Could not generate receipt preview.");

            return File(pdf, "application/pdf", "recibo-preview.pdf");
        }
        catch (DomainValidationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("by-external-id/{externalId:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleByExternalId(Guid externalId)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var sale = await _saleService.GetSaleByExternalIdAsync(externalId);
        if (sale is null)
        {
            return NotFound();
        }

        if (sale.StoreId != storeId)
            return NotFound();

        return Ok(sale);
    }

    [HttpPost("{id:guid}/void")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<SaleResponse>> VoidSale(Guid id)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var sale = await _saleService.GetSaleByIdAsync(id);
        if (sale is null)
            return NotFound();

        if (sale.StoreId != storeId)
            return NotFound();

        try
        {
            var result = await _saleService.VoidSaleAsync(id, userId);
            return Ok(result);
        }
        catch (DomainValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message == "The product stock was modified by another transaction. Please try again.")
        {
            return Conflict(ex.Message);
        }
    }

    [HttpPost("card-payment")]
    public async Task<ActionResult<CardPaymentResponse>> ProcessCardPayment([FromBody] CardPaymentRequest request)
    {
        if (!_posSettings.MercadoPago.Enabled)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "MercadoPago is disabled.");
        }

        if (request.Items.Count == 0)
        {
            return BadRequest(new CardPaymentResponse { Success = false, ErrorMessage = "At least one item is required." });
        }

        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var cashierId))
        {
            return Unauthorized();
        }

        var externalRef = request.ExternalId == Guid.Empty ? Guid.NewGuid().ToString() : request.ExternalId.ToString();

        var (success, paymentId, statusDetail, errorMessage) = await _paymentService.ProcessCardPaymentAsync(
            request.Token,
            request.PaymentMethodId,
            request.Installments,
            request.IssuerId,
            request.PayerEmail,
            request.Amount,
            externalRef);

        if (!success)
        {
            return Ok(new CardPaymentResponse
            {
                Success = false,
                PaymentId = paymentId,
                StatusDetail = statusDetail,
                ErrorMessage = errorMessage
            });
        }

        try
        {
            var saleRequest = new CreateSaleRequest
            {
                ExternalId = request.ExternalId == Guid.Empty ? Guid.NewGuid() : request.ExternalId,
                CashTendered = 0,
                PaymentMethod = "card",
                Items = request.Items
            };

            var result = await _saleService.CreateSaleAsync(storeId.Value, saleRequest, cashierId);

            if (result is null)
            {
                return Ok(new CardPaymentResponse { Success = false, ErrorMessage = "Could not create sale." });
            }

            return Ok(new CardPaymentResponse
            {
                Success = true,
                Sale = result.Sale,
                PaymentId = paymentId,
                StatusDetail = statusDetail
            });
        }
        catch (DomainValidationException ex)
        {
            return Ok(new CardPaymentResponse { Success = false, ErrorMessage = ex.Message, PaymentId = paymentId, StatusDetail = statusDetail });
        }
        catch (InvalidOperationException ex) when (ex.Message == "The product stock was modified by another transaction. Please try again.")
        {
            return Conflict(ex.Message);
        }
    }

    [HttpPost("payment-preference")]
    [Authorize]
    public async Task<ActionResult<PaymentPreferenceResponse>> CreatePaymentPreference([FromBody] PaymentPreferenceRequest request)
    {
        if (!_posSettings.MercadoPago.Enabled)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "MercadoPago is disabled.");
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var cashierId))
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

            return Ok(new PaymentPreferenceResponse
            {
                InitPoint = initPoint,
                PreferenceId = preferenceId,
                PublicKey = _paymentService.GetPublicKey()
            });
        }
        catch (DomainValidationException ex)
        {
            _logger.LogError(ex, "Error creating POS payment preference for user {UserId}", cashierId);
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Error creating POS payment preference for user {UserId}", cashierId);
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("mercadopago-config")]
    [AllowAnonymous]
    public ActionResult<MercadoPagoConfig> GetMercadoPagoConfig()
    {
        return Ok(new MercadoPagoConfig
        {
            Enabled = _posSettings.MercadoPago.Enabled,
            PublicKey = _posSettings.MercadoPago.Enabled ? _paymentService.GetPublicKey() : string.Empty
        });
    }
}
