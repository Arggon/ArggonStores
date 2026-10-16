using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Customers;
using ArggonStores.Shared.Customers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

/// <summary>Clientes: the store's own customer list (manager only, scoped to the caller's store).</summary>
[ApiController]
[Route("api/customers")]
[Authorize]
[RequireStore]
public class CustomersController : ControllerBase
{
    private readonly IStoreCustomerService _service;
    private readonly ILogger<CustomersController> _logger;

    public CustomersController(IStoreCustomerService service, ILogger<CustomersController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<StoreCustomerDto>>> List([FromQuery] string? search)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        return Ok(await _service.ListAsync(storeId, search, HttpContext.RequestAborted));
    }

    /// <summary>GET /api/customers/lookup?q= : POS customer picker (cashiers too), minimal fields, max 8.</summary>
    [HttpGet("lookup")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<List<StoreCustomerLookupDto>>> Lookup([FromQuery] string? q)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        return Ok(await _service.LookupAsync(storeId, q, HttpContext.RequestAborted));
    }

    /// <summary>GET /api/customers/{id}/history : counter sales + paid online orders, newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<StoreCustomerHistoryItem>>> History(Guid id)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        var rows = await _service.GetHistoryAsync(storeId, id, HttpContext.RequestAborted);
        return rows is null ? NotFound() : Ok(rows);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreCustomerDto>> Get(Guid id)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        var dto = await _service.GetAsync(storeId, id, HttpContext.RequestAborted);
        return dto is null ? NotFound() : Ok(dto);
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreCustomerDto>> Create([FromBody] SaveStoreCustomerRequest request)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        try
        {
            var dto = await _service.CreateAsync(storeId, request, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
        }
        catch (StoreCustomerOperationException ex)
        {
            return Rejected(ex);
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreCustomerDto>> Update(Guid id, [FromBody] SaveStoreCustomerRequest request)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        try
        {
            var dto = await _service.UpdateAsync(storeId, id, request, HttpContext.RequestAborted);
            return dto is null ? NotFound() : Ok(dto);
        }
        catch (StoreCustomerOperationException ex)
        {
            return Rejected(ex);
        }
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> Delete(Guid id)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        return await _service.DeleteAsync(storeId, id, HttpContext.RequestAborted) ? NoContent() : NotFound();
    }

    private ActionResult Rejected(StoreCustomerOperationException ex)
    {
        _logger.LogInformation("Customer operation rejected: {Message}", ex.Message);
        var status = ex.IsConflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
        return Problem(detail: ex.Message, statusCode: status);
    }
}
