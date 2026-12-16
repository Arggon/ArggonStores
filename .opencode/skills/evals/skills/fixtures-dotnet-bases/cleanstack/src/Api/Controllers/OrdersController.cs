using Clean.Infrastructure;
using Clean.Shared;
using Microsoft.AspNetCore.Mvc;

namespace Clean.Api.Controllers;

[ApiController]
[Route("api/v1/orders")]
public class OrdersController : ControllerBase
{
    private readonly OrderService _orders;

    public OrdersController(OrderService orders)
    {
        _orders = orders;
    }

    [HttpPost]
    public async Task<ActionResult<Guid>> Create(OrderCreateRequest request, CancellationToken ct)
    {
        var id = await _orders.CreateOrderAsync(request, ct);
        return CreatedAtAction(nameof(Create), new { id }, id);
    }
}
