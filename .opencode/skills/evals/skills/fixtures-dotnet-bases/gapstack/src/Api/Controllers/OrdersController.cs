using Gap.Api;
using Gap.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Gap.Api.Controllers;

[ApiController]
[Route("api/orders")]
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
