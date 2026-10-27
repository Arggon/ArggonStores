using System.Security.Claims;
using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared;
using ArggonStores.Domain.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/sales")]
[Authorize]
[RequireStore]
public class SalesController : ControllerBase
{
    private readonly ISaleService _saleService;
    private readonly IPaymentService _paymentService;
    private readonly IReceiptService _receiptService;
    private readonly IStoreMercadoPagoResolver _mercadoPagoResolver;
    private readonly PosSettings _posSettings;
    private readonly ILogger<SalesController> _logger;

    public SalesController(
        ISaleService saleService,
        IPaymentService paymentService,
        IReceiptService receiptService,
        IStoreMercadoPagoResolver mercadoPagoResolver,
        PosSettings posSettings,
        ILogger<SalesController> logger)
    {
        _saleService = saleService;
        _paymentService = paymentService;
        _receiptService = receiptService;
        _mercadoPagoResolver = mercadoPagoResolver;
        _posSettings = posSettings;
        _logger = logger;
    }

    [HttpPost]
    public async Task<ActionResult<SaleResponse>> CreateSale([FromBody] CreateSaleRequest request)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var cashierId = User.GetUserId();
        if (cashierId is null)
        {
            return Unauthorized();
        }

        try
        {
            var result = await _saleService.CreateSaleAsync(storeId.Value, request, cashierId.Value, HttpContext.RequestAborted);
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
            _logger.LogWarning(ex, "Error creating sale for store {StoreId}", storeId);
            return BadRequest(ex.Message);
        }
        catch (ReceiptNumberConflictException ex)
        {
            // Receipt numbering lost the (StoreId, ReceiptNumber) unique index
            // for every retry attempt — a retryable conflict, not a server fault.
            _logger.LogWarning(ex, "Receipt number conflict creating sale for store {StoreId}", storeId);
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
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        var result = await _saleService.GetSalesAsync(search, page, pageSize, fromDate, toDate, storeId, HttpContext.RequestAborted);
        return Ok(result);
    }

    [HttpGet("stats")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<SalesStatsResponse>> GetStats()
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        var stats = await _saleService.GetSalesStatsAsync(storeId, HttpContext.RequestAborted);
        return Ok(stats);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleById(Guid id)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var sale = await _saleService.GetSaleByIdAsync(id, HttpContext.RequestAborted);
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
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var sale = await _saleService.GetSaleByIdAsync(id, HttpContext.RequestAborted);
        if (sale is null)
            return NotFound();

        if (sale.StoreId != storeId)
            return NotFound();

        var pdf = await _receiptService.GenerateReceiptPdfAsync(id, storeId.Value, HttpContext.RequestAborted);
        if (pdf.Length == 0)
            return NotFound();

        return File(pdf, "application/pdf", $"recibo-{sale.ReceiptNumber}.pdf");
    }

    [HttpPost("receipt-preview")]
    public async Task<ActionResult> PreviewReceiptPdf([FromBody] CreateSaleRequest request)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        if (User.GetUserId() is null)
            return Unauthorized();

        try
        {
            var cashierName = User.FindFirstValue("FullName") ?? "Unknown";
            var pdf = await _receiptService.GenerateReceiptPreviewPdfAsync(storeId.Value, request, cashierName, HttpContext.RequestAborted);
            if (pdf.Length == 0)
                return BadRequest("Could not generate receipt preview.");

            return File(pdf, "application/pdf", "recibo-preview.pdf");
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error generating receipt preview for store {StoreId}", storeId);
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("by-external-id/{externalId:guid}")]
    public async Task<ActionResult<SaleResponse>> GetSaleByExternalId(Guid externalId)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var sale = await _saleService.GetSaleByExternalIdAsync(externalId, HttpContext.RequestAborted);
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
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var userId = User.GetUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var sale = await _saleService.GetSaleByIdAsync(id, HttpContext.RequestAborted);
        if (sale is null)
            return NotFound();

        if (sale.StoreId != storeId)
            return NotFound();

        try
        {
            var result = await _saleService.VoidSaleAsync(id, userId.Value, HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error voiding sale {SaleId}", id);
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("card-payment")]
    public async Task<ActionResult<CardPaymentResponse>> ProcessCardPayment([FromBody] CardPaymentRequest request)
    {
        // The global PosSettings.MercadoPago block only gates payments behind the rollback
        // fallback flag (design D6); in per-store mode availability is resolved per store.
#pragma warning disable CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
        if (_posSettings.MercadoPago.FallbackEnabled && !_posSettings.MercadoPago.Enabled)
#pragma warning restore CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "Mercado Pago no está disponible en este momento.");
        }

        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var cashierId = User.GetUserId();
        if (cashierId is null)
        {
            return Unauthorized();
        }

        // Per-store availability (spec pos-mercadopago-availability): a store without
        // configured credentials behaves exactly as MercadoPago disabled. The resolver
        // returns null when the store has no per-store credentials and the global fallback
        // does not apply, so the request is rejected before any SDK call is made.
        var credentials = await _mercadoPagoResolver.ResolveAsync(storeId.Value, HttpContext.RequestAborted);
        if (credentials is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "Mercado Pago no está disponible en este momento.");
        }

        // Validate the POS-selected customer BEFORE charging the card, so a stale or
        // foreign customer id never leaves a captured payment without a sale.
        try
        {
            await _saleService.ResolveCustomerAsync(storeId.Value, request.CustomerId, HttpContext.RequestAborted);
        }
        catch (DomainValidationException ex)
        {
            return BadRequest(ex.Message);
        }

        var externalRef = request.ExternalId == Guid.Empty ? Guid.NewGuid().ToString() : request.ExternalId.ToString();

        var (success, paymentId, statusDetail, errorMessage) = await _paymentService.ProcessCardPaymentAsync(
            storeId.Value,
            request.Token,
            request.PaymentMethodId,
            request.Installments,
            request.IssuerId,
            request.PayerEmail,
            request.Amount,
            externalRef,
            HttpContext.RequestAborted);

        if (!success)
        {
            return UnprocessableEntity(UnprocessablePaymentProblem(errorMessage, paymentId, statusDetail));
        }

        try
        {
            var saleRequest = new CreateSaleRequest
            {
                ExternalId = request.ExternalId == Guid.Empty ? Guid.NewGuid() : request.ExternalId,
                CashTendered = 0,
                PaymentMethod = "card",
                Items = request.Items,
                CustomerId = request.CustomerId
            };

            var result = await _saleService.CreateSaleAsync(storeId.Value, saleRequest, cashierId.Value, HttpContext.RequestAborted);

            if (result is null)
            {
                return UnprocessableEntity(UnprocessablePaymentProblem("Could not create sale.", paymentId, statusDetail));
            }

            return Ok(new CardPaymentResponse
            {
                Success = true,
                Sale = result.Sale,
                PaymentId = paymentId,
                StatusDetail = statusDetail
            });
        }
        catch (InsufficientStockException ex)
        {
            _logger.LogWarning(ex, "Insufficient stock creating sale from card payment for store {StoreId}", storeId);
            return BadRequest(ex.Message);
        }
        catch (ReceiptNumberConflictException ex)
        {
            _logger.LogWarning(ex, "Receipt number conflict creating sale from card payment for store {StoreId}", storeId);
            return Conflict(ex.Message);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error creating sale from card payment for store {StoreId}", storeId);
            return UnprocessableEntity(UnprocessablePaymentProblem(ex.Message, paymentId, statusDetail));
        }
    }

    private static ProblemDetails UnprocessablePaymentProblem(string? detail, long? paymentId, string? statusDetail)
    {
        var problem = new ProblemDetails
        {
            Title = "Unprocessable Entity",
            Type = "about:blank",
            Detail = detail,
            Status = StatusCodes.Status422UnprocessableEntity
        };

        if (paymentId is not null)
        {
            problem.Extensions["paymentId"] = paymentId;
        }

        if (statusDetail is not null)
        {
            problem.Extensions["statusDetail"] = statusDetail;
        }

        return problem;
    }

    [HttpPost("payment-preference")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.PaymentPreference)]
    public async Task<ActionResult<PaymentPreferenceResponse>> CreatePaymentPreference([FromBody] PaymentPreferenceRequest request)
    {
        // Global PosSettings.MercadoPago block is honored only behind the rollback fallback
        // flag (design D6); in per-store mode availability is resolved per store.
#pragma warning disable CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
        if (_posSettings.MercadoPago.FallbackEnabled && !_posSettings.MercadoPago.Enabled)
#pragma warning restore CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "Mercado Pago no está disponible en este momento.");
        }

        var cashierId = User.GetUserId();
        if (cashierId is null)
        {
            return Unauthorized();
        }

        var storeId = User.GetStoreId();
        if (storeId is null)
        {
            return Forbid();
        }

        // Per-store availability (spec pos-mercadopago-availability): a store without
        // configured credentials behaves exactly as MercadoPago disabled. The resolver
        // returns null when the store has no per-store credentials and the global fallback
        // does not apply, so the request is rejected before any SDK call is made.
        var credentials = await _mercadoPagoResolver.ResolveAsync(storeId.Value, HttpContext.RequestAborted);
        if (credentials is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "Mercado Pago no está disponible en este momento.");
        }

        try
        {
            var (initPoint, preferenceId) = await _paymentService.CreatePosPaymentPreferenceAsync(
                storeId.Value,
                request.Amount,
                request.ExternalReference ?? Guid.NewGuid().ToString(),
                cashierId.Value,
                HttpContext.RequestAborted
            );

            return Ok(new PaymentPreferenceResponse
            {
                InitPoint = initPoint,
                PreferenceId = preferenceId,
                PublicKey = credentials.PublicKey
            });
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error creating POS payment preference for user {UserId}", cashierId);
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Error creating POS payment preference for user {UserId}", cashierId);
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("mercadopago-config")]
    [Authorize]
    public async Task<ActionResult<MercadoPagoConfig>> GetMercadoPagoConfig()
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
        {
            return Forbid();
        }

        var credentials = await _mercadoPagoResolver.ResolveAsync(storeId.Value, HttpContext.RequestAborted);

        return Ok(new MercadoPagoConfig
        {
            Enabled = credentials is not null,
            PublicKey = credentials?.PublicKey ?? string.Empty
        });
    }
}
