using ArggonStores.Shared.Store;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>Merchant withdrawal inbox (#749 MVP): list, accept and disabled flag.</summary>
public class WithdrawalRequestsPageTest : BunitContext
{
    private readonly Mock<IWithdrawalClient> _client = new();
    private readonly Mock<IFeatureFlags> _flags = new();

    public WithdrawalRequestsPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _flags.SetupGet(f => f.IsWithdrawalRequestsEnabled).Returns(true);
        Services.AddSingleton(_client.Object);
        Services.AddSingleton(_flags.Object);
        Services.AddSingleton<ILogger<WithdrawalRequests>>(NullLogger<WithdrawalRequests>.Instance);
    }

    private static WithdrawalRequestMerchantDto Pending() => new()
    {
        Id = Guid.NewGuid(),
        OrderId = Guid.NewGuid(),
        BuyerName = "Buyer Test",
        BuyerEmail = "buyer@test.com",
        ClaimCode = "ABCD2345",
        Status = "MerchantNotified",
        RequestedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
        MerchantResponseDeadlineAt = DateTime.UtcNow.AddHours(72)
    };

    [Fact]
    public void RendersPendingRequestAndAcceptsIt()
    {
        var pending = Pending();
        var accepted = new WithdrawalRequestMerchantDto
        {
            Id = pending.Id,
            OrderId = pending.OrderId,
            BuyerName = pending.BuyerName,
            BuyerEmail = pending.BuyerEmail,
            ClaimCode = pending.ClaimCode,
            Status = "Accepted",
            RequestedAt = pending.RequestedAt,
            UpdatedAt = DateTime.UtcNow,
            MerchantResponseDeadlineAt = pending.MerchantResponseDeadlineAt
        };
        _client.Setup(c => c.GetMerchantListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<WithdrawalRequestMerchantDto> { pending });
        _client.Setup(c => c.AcceptAsync(pending.Id, It.IsAny<CancellationToken>())).ReturnsAsync(accepted);

        var cut = Render<WithdrawalRequests>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='withdrawal-row-{pending.Id}']")));
        cut.Find($"[data-testid='withdrawal-accept-{pending.Id}']").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains("Aceptada", cut.Find($"[data-testid='withdrawal-row-{pending.Id}']").TextContent));
        _client.Verify(c => c.AcceptAsync(pending.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void DisabledFlag_ShowsNotice()
    {
        _flags.SetupGet(f => f.IsWithdrawalRequestsEnabled).Returns(false);

        var cut = Render<WithdrawalRequests>();

        Assert.NotNull(cut.Find("[data-testid='withdrawal-requests-disabled']"));
        _client.Verify(c => c.GetMerchantListAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
