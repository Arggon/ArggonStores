using ArggonStores.Api.Controllers;
using ArggonStores.Application.Orders;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Controllers;

public class WithdrawalControllerTests
{
    private readonly Mock<IWithdrawalService> _service = new();
    private readonly WithdrawalOptions _options = new();

    private WithdrawalController CreateController() => new(
        _service.Object,
        Options.Create(_options));

    [Fact]
    public async Task Create_when_the_channel_is_disabled_returns_not_found_without_calling_the_service()
    {
        _options.WithdrawalRequestsEnabled = false;

        var result = await CreateController().Create(new WithdrawalRequestCreateRequest(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        _service.Verify(s => s.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_when_the_channel_is_enabled_returns_the_created_request()
    {
        var created = new WithdrawalRequestCreatedDto
        {
            ClaimCode = "ABCD2345",
            Status = "MerchantNotified",
            RequestedAt = DateTime.UtcNow,
            MerchantResponseDeadlineAt = DateTime.UtcNow.AddHours(72),
            StoreName = "Tienda Test"
        };
        _service.Setup(s => s.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(created);

        var result = await CreateController().Create(new WithdrawalRequestCreateRequest(), CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(created, ok.Value);
    }

    [Fact]
    public async Task Create_maps_validation_errors_to_bad_request()
    {
        _service.Setup(s => s.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Error.Validation("Withdrawal.OutOfWindow", "El plazo ya venció."));

        var result = await CreateController().Create(new WithdrawalRequestCreateRequest(), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Create_maps_unknown_orders_to_not_found()
    {
        _service.Setup(s => s.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Error.NotFound("Withdrawal.OrderNotFound", "No encontramos un pedido con esos datos."));

        var result = await CreateController().Create(new WithdrawalRequestCreateRequest(), CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetStatus_when_the_channel_is_disabled_returns_not_found()
    {
        _options.WithdrawalRequestsEnabled = false;

        var result = await CreateController().GetStatus(Guid.NewGuid(), "ABCD2345", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Merchant_actions_when_the_channel_is_disabled_return_not_found()
    {
        _options.WithdrawalRequestsEnabled = false;
        var controller = CreateController();

        Assert.IsType<NotFoundResult>(await controller.ListForStore(CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.Accept(Guid.NewGuid(), CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.Reject(Guid.NewGuid(), new WithdrawalRejectRequest(), CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.MarkRefunded(Guid.NewGuid(), new WithdrawalRefundedRequest(), CancellationToken.None));
    }
}
