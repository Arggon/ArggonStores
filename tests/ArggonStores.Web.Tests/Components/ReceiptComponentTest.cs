using ArggonStores.Web.Components;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class ReceiptComponentTest : BunitContext
{
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();

    public ReceiptComponentTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(_shortcuts.Object);

        Services.AddSingleton(new Mock<IReceiptPrintService>().Object);
        Services.AddSingleton(new Mock<IStoreCrudService>().Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);
    }

    [Theory]
    [InlineData("Cash", "Efectivo")]
    [InlineData("Card", "Tarjeta")]
    public void ShowsCorrectSpanishLabelForPaymentMethod(string paymentMethod, string expectedLabel)
    {
        var sale = new SaleResponse
        {
            Id = Guid.NewGuid(),
            ReceiptNumber = "REC-001",
            PaymentMethod = paymentMethod,
            Status = "Completed",
            Total = 100m,
            Items = new List<SaleItemResponse>()
        };

        var cut = Render<Receipt>(p => p
            .Add(c => c.Sale, sale)
            .Add(c => c.OnNewSale, EventCallback.Factory.Create(this, () => { })));

        cut.WaitForAssertion(() => Assert.Contains(expectedLabel, cut.Markup));
    }

    [Fact]
    public void ShowsBadgeWithCorrectVariant()
    {
        var sale = new SaleResponse
        {
            Id = Guid.NewGuid(),
            ReceiptNumber = "REC-002",
            PaymentMethod = "Card",
            Status = "Completed",
            Total = 50m,
            Items = new List<SaleItemResponse>()
        };

        var cut = Render<Receipt>(p => p
            .Add(c => c.Sale, sale)
            .Add(c => c.OnNewSale, EventCallback.Factory.Create(this, () => { })));

        cut.WaitForAssertion(() => Assert.Contains("Tarjeta", cut.Markup));
        // Verify badge variant is secondary (Tarjeta)
        Assert.Contains("bg-secondary/10 text-secondary", cut.Markup);
    }
}
