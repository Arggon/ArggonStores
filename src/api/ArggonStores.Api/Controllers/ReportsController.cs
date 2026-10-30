using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Reports;
using ArggonStores.Shared.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

/// <summary>Reportes: sales by day and product, cash shifts and stock for the caller's store.</summary>
[ApiController]
[Route("api/reports")]
[Authorize(Roles = "Manager")]
[RequireStore]
[StoreAccessAllow(StoreAccessAllowKind.Export)]
public class ReportsController : ControllerBase
{
    private readonly IReportService _service;
    private readonly ILogger<ReportsController> _logger;

    public ReportsController(IReportService service, ILogger<ReportsController> logger)
    {
        _service = service;
        _logger = logger;
    }

    /// <summary>GET /api/reports?from=yyyy-MM-dd&amp;to=yyyy-MM-dd (store-local dates, inclusive; default last 7 days).</summary>
    [HttpGet]
    public async Task<ActionResult<StoreReportResponse>> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        if (User.GetStoreId() is not { } storeId) return Forbid();
        try
        {
            return Ok(await _service.GetAsync(storeId, from, to, HttpContext.RequestAborted));
        }
        catch (ReportRangeException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error building report for store {StoreId}", storeId);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }
}
