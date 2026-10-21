using System.Security.Claims;
using ArggonStores.Api.Extensions;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.CashShift;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/cash")]
[Authorize]
public class CashController : ControllerBase
{
    private readonly ICashShiftService _cashShiftService;
    private readonly IUserRepository _userRepository;
    private readonly ILogger<CashController> _logger;

    public CashController(
        ICashShiftService cashShiftService,
        IUserRepository userRepository,
        ILogger<CashController> logger)
    {
        _cashShiftService = cashShiftService;
        _userRepository = userRepository;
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

    private async Task<Guid> GetCurrentUserIdAsync()
    {
        var userIdValue = User.FindFirstValue("UserId")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdValue is null || !Guid.TryParse(userIdValue, out var userId))
            throw new UnauthorizedAccessException();
        return userId;
    }

    [HttpPost("start-shift")]
    [Authorize(Roles = "Cashier,Manager")]
    public async Task<ActionResult<CashShiftResponse>> StartShift([FromBody] StartShiftRequest request)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId == null) return BadRequest("Store not found");

        var cashierId = await GetCurrentUserIdAsync();
        var result = await _cashShiftService.StartShiftAsync(storeId.Value, cashierId, request, HttpContext.RequestAborted);

        if (result.IsError)
        {
            _logger.LogWarning("Error starting cash shift: {Error}", result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return CreatedAtAction(nameof(GetCurrentShift), null, result.Value);
    }

    [HttpPost("end-shift")]
    [Authorize(Roles = "Cashier,Manager")]
    public async Task<ActionResult<CashShiftResponse>> EndShift([FromBody] EndShiftRequest request)
    {
        try
        {
            var cashierId = await GetCurrentUserIdAsync();
            var result = await _cashShiftService.EndShiftAsync(cashierId, request, HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error ending cash shift");
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Error ending cash shift");
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("pay-in")]
    [Authorize(Roles = "Cashier,Manager")]
    public async Task<ActionResult<CashTransactionResponse>> PayIn([FromBody] PayInRequest request)
    {
        try
        {
            var cashierId = await GetCurrentUserIdAsync();
            var result = await _cashShiftService.PayInAsync(cashierId, request, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetCurrentShift), null, result);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error processing cash shift pay-in");
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Error processing cash shift pay-in");
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("pay-out")]
    [Authorize(Roles = "Cashier,Manager")]
    public async Task<ActionResult<CashTransactionResponse>> PayOut([FromBody] PayOutRequest request)
    {
        try
        {
            var cashierId = await GetCurrentUserIdAsync();
            var result = await _cashShiftService.PayOutAsync(cashierId, request, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetCurrentShift), null, result);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error processing cash shift pay-out");
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Error processing cash shift pay-out");
            return BadRequest(ex.Message);
        }
    }

    // issue #693: "no open shift" is an expected empty result, not an error —
    // answering 204 No Content keeps every POS load without a shift free of a
    // console 404. The web client reads 204 as a successful null result.
    [HttpGet("current-shift")]
    [Authorize(Roles = "Cashier,Manager")]
    [ProducesResponseType(typeof(CashShiftResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<CashShiftResponse>> GetCurrentShift()
    {
        var cashierId = await GetCurrentUserIdAsync();
        var result = await _cashShiftService.GetCurrentShiftAsync(cashierId, HttpContext.RequestAborted);
        if (result == null) return NoContent();
        return Ok(result);
    }

    [HttpGet("shifts")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<PaginatedResponse<CashShiftSummary>>> GetShifts([FromQuery] ShiftQueryParameters query)
    {
        var storeId = User.GetStoreId();
        if (storeId == null) return BadRequest("Store not found");

        var result = await _cashShiftService.GetShiftsAsync(storeId.Value, query, HttpContext.RequestAborted);
        return Ok(result);
    }

    [HttpGet("shifts/pending-reconciliation")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<PaginatedResponse<CashShiftSummary>>> GetPendingReconciliation([FromQuery] ShiftQueryParameters query)
    {
        var storeId = User.GetStoreId();
        if (storeId == null) return BadRequest("Store not found");

        var result = await _cashShiftService.GetPendingReconciliationAsync(storeId.Value, query, HttpContext.RequestAborted);
        return Ok(result);
    }

    [HttpPost("shifts/{id}/approve")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<CashShiftSummary>> ApproveShift(Guid id)
    {
        try
        {
            var storeId = await GetCurrentUserStoreIdAsync();
            if (storeId == null) return BadRequest("Store not found");

            var callerId = await GetCurrentUserIdAsync();
            var result = await _cashShiftService.ApproveAsync(id, storeId.Value, callerId, HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error approving cash shift {ShiftId}", id);
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Error approving cash shift {ShiftId}", id);
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("shifts/{id}/adjust")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<CashShiftSummary>> AdjustShift(Guid id, [FromBody] AdjustShiftRequest request)
    {
        try
        {
            var storeId = await GetCurrentUserStoreIdAsync();
            if (storeId == null) return BadRequest("Store not found");

            var callerId = await GetCurrentUserIdAsync();
            var result = await _cashShiftService.AdjustAsync(id, storeId.Value, callerId, request, HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error adjusting cash shift {ShiftId}", id);
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Error adjusting cash shift {ShiftId}", id);
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("shifts/{id}/report")]
    [Authorize(Roles = "Cashier,Manager")]
    public async Task<ActionResult<CashShiftReport>> GetShiftReport(Guid id)
    {
        try
        {
            var storeId = User.GetStoreId();
            if (storeId == null) return BadRequest("Store not found");

            var callerId = User.GetUserId();
            if (callerId == null) return Unauthorized();

            var isManager = User.IsInRole("Manager");

            var result = await _cashShiftService.GetShiftReportAsync(id, storeId.Value, callerId.Value, isManager, HttpContext.RequestAborted);
            if (result == null) return NotFound();
            return Ok(result);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Unauthorized access to shift report {ShiftId}", id);
            return StatusCode(StatusCodes.Status403Forbidden);
        }
    }
}
