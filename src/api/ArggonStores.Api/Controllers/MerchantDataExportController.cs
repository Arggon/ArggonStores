using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Export;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Merchant operational data export (Terms / DPA A.8). Scoped to the JWT StoreId only.
/// Available in every subscription state when CanExport is true (Active, ReadOnly,
/// Suspended, Cancelled / baja). Manager-only.
/// </summary>
[ApiController]
[Route("api/export")]
[Authorize(Roles = "Manager")]
[RequireStore]
[StoreAccessAllow(StoreAccessAllowKind.Export)]
[EnableRateLimiting(RateLimitPolicies.DataExport)]
public sealed class MerchantDataExportController : ControllerBase
{
    private readonly IMerchantDataExportService _export;
    private readonly ILogger<MerchantDataExportController> _logger;

    public MerchantDataExportController(
        IMerchantDataExportService export,
        ILogger<MerchantDataExportController> logger)
    {
        _export = export;
        _logger = logger;
    }

    /// <summary>GET /api/export/merchant?format=json|csv — store-scoped dump for the caller.</summary>
    [HttpGet("merchant")]
    [Produces("application/json", "text/csv")]
    public async Task<IActionResult> Export([FromQuery] string? format, CancellationToken cancellationToken)
    {
        // Fail closed: StoreId only from the authenticated principal — never from a route/query param.
        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var parsed = ParseFormat(format);
        if (parsed is null)
            return Problem(detail: "format must be json or csv.", statusCode: StatusCodes.Status400BadRequest);

        var userId = User.GetUserId();
        _logger.LogInformation(
            "Merchant data export requested. StoreId={StoreId} UserId={UserId} Format={Format}",
            storeId,
            userId,
            parsed.Value);

        try
        {
            if (userId is null)
                return Forbid();

            var result = await _export.ExportAsync(
                storeId,
                parsed.Value,
                userId.Value.ToString("D"),
                cancellationToken).ConfigureAwait(false);
            return File(result.Content, result.ContentType, result.FileName);
        }
        catch (MerchantDataExportBusyException ex)
        {
            Response.Headers.RetryAfter = ex.RetryAfterSeconds.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, new { detail = ex.Message, retryAfterSeconds = ex.RetryAfterSeconds });
        }
        catch (MerchantDataExportDeniedException ex)
        {
            _logger.LogWarning(
                "Merchant data export denied. StoreId={StoreId} UserId={UserId} Reason={Reason}",
                storeId,
                userId,
                ex.Message);
            return Forbid();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Merchant data export failed. StoreId={StoreId}", storeId);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    private static MerchantDataExportFormat? ParseFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format) || format.Equals("json", StringComparison.OrdinalIgnoreCase))
            return MerchantDataExportFormat.Json;
        if (format.Equals("csv", StringComparison.OrdinalIgnoreCase))
            return MerchantDataExportFormat.Csv;
        return null;
    }
}
