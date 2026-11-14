using ArggonStores.Shared.Store;
using ArggonStores.Web.Pages.Public;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Public buyer withdrawal page (#749 MVP): anonymous form, claim-code acknowledgement,
/// disabled flag surface and the claim-code status lookup.
/// </summary>
public class WithdrawalRequestPageTest : BunitContext
{
    private readonly Mock<IWithdrawalClient> _client = new();
    private readonly Mock<IFeatureFlags> _flags = new();

    public WithdrawalRequestPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _flags.SetupGet(f => f.IsWithdrawalRequestsEnabled).Returns(true);
        Services.AddSingleton(_client.Object);
        Services.AddSingleton(_flags.Object);
        Services.AddSingleton<ILogger<WithdrawalRequestPage>>(NullLogger<WithdrawalRequestPage>.Instance);
    }

    [Fact]
    public void DisabledFlag_HidesTheFormAndShowsNotice()
    {
        _flags.SetupGet(f => f.IsWithdrawalRequestsEnabled).Returns(false);

        var cut = Render<WithdrawalRequestPage>();

        Assert.NotNull(cut.Find("[data-testid='withdrawal-disabled']"));
        Assert.Empty(cut.FindAll("[data-testid='withdrawal-create-card']"));
    }

    [Fact]
    public void Create_SubmitsOrderAndShowsClaimCode()
    {
        var orderId = Guid.NewGuid();
        _client.Setup(c => c.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WithdrawalRequestCreatedDto
            {
                ClaimCode = "ABCD2345",
                Status = "MerchantNotified",
                RequestedAt = DateTime.UtcNow,
                MerchantResponseDeadlineAt = DateTime.UtcNow.AddHours(72),
                StoreName = "Tienda Test"
            });

        var cut = Render<WithdrawalRequestPage>();
        cut.Find("[data-testid='withdrawal-order-id']").Input(orderId.ToString());
        cut.Find("[data-testid='withdrawal-email']").Input("buyer@test.com");
        cut.Find("[data-testid='withdrawal-create-submit']").Click();

        cut.WaitForAssertion(() =>
            Assert.Equal("ABCD2345", cut.Find("[data-testid='withdrawal-claim-code']").TextContent.Trim()));
        _client.Verify(c => c.CreateAsync(
            It.Is<WithdrawalRequestCreateRequest>(r => r.OrderId == orderId && r.Email == "buyer@test.com"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Status_UnknownClaimCode_ShowsError()
    {
        _client.Setup(c => c.GetStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArggonStores.Web.Models.ApiException(404, null, "not found"));

        var cut = Render<WithdrawalRequestPage>();
        cut.Find("[data-testid='withdrawal-status-order-id']").Input(Guid.NewGuid().ToString());
        cut.Find("[data-testid='withdrawal-status-claim-code']").Input("ZZZZ9999");
        cut.Find("[data-testid='withdrawal-status-submit']").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains("No encontramos esa solicitud", cut.Find("[data-testid='withdrawal-status-error']").TextContent));
    }
}
