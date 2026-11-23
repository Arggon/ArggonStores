using ArggonStores.Web.Components;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;









public class ReceiptComponentTest : BunitContext
{
    private static readonly byte[] PdfBytes = [0x25, 0x50, 0x44, 0x46];

    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();
    private readonly Mock<IReceiptPrintService> _print = new();
    private readonly Mock<IStoreCrudService> _store = new();
    private readonly Mock<IApiClient> _api = new();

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

        Services.AddSingleton(_print.Object);
        Services.AddSingleton(_store.Object);
        Services.AddSingleton(_api.Object);





        JSInterop
            .SetupModule("./js/receipt-pdf.js")
            .Setup<string>("createPdfBlobUrl", PdfBytes)
            .SetResult("blob:mock-receipt");



        _api
            .Setup(a => a.GetRawAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PdfBytes);
    }

    private IRenderedComponent<Receipt> RenderReceipt()
    {
        var sale = new SaleResponse
        {
            Id = Guid.NewGuid(),
            ReceiptNumber = "REC-001",
            PaymentMethod = "Cash",
            Status = "Completed",
            Total = 100m,
            Items = new List<SaleItemResponse>()
        };

        var cut = Render<Receipt>(p => p
            .Add(c => c.Sale, sale)
            .Add(c => c.OnNewSale, EventCallback.Factory.Create(this, () => { })));


        cut.WaitForState(() => !cut
            .Find("[data-testid='receipt-pdf-view']")
            .GetAttribute("class")!
            .Contains("hidden"));
        return cut;
    }

    private void SetupPrintFailure(string message = "Impresora no disponible")
        => _print
            .Setup(s => s.PrintThermalAsync(It.IsAny<SaleResponse>(), It.IsAny<StoreDto>()))
            .ThrowsAsync(new InvalidOperationException(message));

    private void ClickThermalPrint(IRenderedComponent<Receipt> cut)
        => cut.Find("[data-testid='receipt-thermal-print']").Click();

    private void WaitForPrintHandled(IRenderedComponent<Receipt> cut, int expectedPrintCalls)
        => cut.WaitForAssertion(() =>
        {
            Assert.Equal(expectedPrintCalls, _print.Invocations.Count(i => i.Method.Name == nameof(IReceiptPrintService.PrintThermalAsync)));

            Assert.True(cut.Find("[data-testid='receipt-thermal-print']").HasAttribute("disabled") is false);
        });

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

        Assert.Contains("bg-secondary/10 text-secondary", cut.Markup);
    }

    [Fact]
    public void PrintFailure_ShowsPrintErrorAndKeepsReceiptPdfVisible()
    {
        SetupPrintFailure();
        var cut = RenderReceipt();

        ClickThermalPrint(cut);

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[data-testid='receipt-print-error']");
            Assert.Contains("Impresora no disponible", banner.TextContent);
        });

        Assert.Empty(cut.FindAll("[data-testid='receipt-pdf-error']"));

        Assert.DoesNotContain(
            "hidden",
            cut.Find("[data-testid='receipt-pdf-view']").GetAttribute("class")!);
    }

    [Fact]
    public void PrintRetry_ReinvokesPrintServiceWithoutReloadingPdf()
    {
        SetupPrintFailure();
        var cut = RenderReceipt();
        ClickThermalPrint(cut);
        WaitForPrintHandled(cut, 1);

        cut.Find("[data-testid='receipt-print-retry']").Click();

        WaitForPrintHandled(cut, 2);

        Assert.Equal(2, _print.Invocations.Count(i => i.Method.Name == nameof(IReceiptPrintService.PrintThermalAsync)));
        Assert.Equal(1, _api.Invocations.Count(i => i.Method.Name == nameof(IApiClient.GetRawAsync)));
    }

    [Fact]
    public void PrintRetry_WhenPrintSucceeds_ClearsErrorBanner()
    {
        _print
            .SetupSequence(s => s.PrintThermalAsync(It.IsAny<SaleResponse>(), It.IsAny<StoreDto>()))
            .ThrowsAsync(new InvalidOperationException("Impresora no disponible"))
            .Returns(Task.CompletedTask);
        var cut = RenderReceipt();
        ClickThermalPrint(cut);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='receipt-print-error']")));

        cut.Find("[data-testid='receipt-print-retry']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='receipt-print-error']")));
        Assert.Equal(2, _print.Invocations.Count(i => i.Method.Name == nameof(IReceiptPrintService.PrintThermalAsync)));
        Assert.Equal(1, _api.Invocations.Count(i => i.Method.Name == nameof(IApiClient.GetRawAsync)));
    }

    [Fact]
    public void PdfRetry_StillReloadsThePdf_NotThePrint()
    {

        _api
            .Setup(a => a.GetRawAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<byte>());
        var cut = Render<Receipt>(p => p
            .Add(c => c.Sale, new SaleResponse
            {
                Id = Guid.NewGuid(),
                ReceiptNumber = "REC-003",
                Status = "Completed",
                Total = 10m,
                Items = new List<SaleItemResponse>()
            })
            .Add(c => c.OnNewSale, EventCallback.Factory.Create(this, () => { })));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='receipt-pdf-error']")));

        cut.Find("[data-testid='receipt-pdf-retry']").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, _api.Invocations.Count(i => i.Method.Name == nameof(IApiClient.GetRawAsync))));
        Assert.Equal(0, _print.Invocations.Count(i => i.Method.Name == nameof(IReceiptPrintService.PrintThermalAsync)));
    }











    [Fact]
    public void Shown_RendersDialogSemantics_NamedByLabel()
    {
        var cut = RenderReceipt();

        var dialog = cut.Find("#pos-receipt");
        Assert.Equal("dialog", dialog.GetAttribute("role"));
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.Equal("Recibo de venta", dialog.GetAttribute("aria-label"));
        Assert.Equal("-1", dialog.GetAttribute("tabindex"));
    }

    [Fact]
    public void Shown_ActivatesProtocol_ReleasingWhenSaleIsCleared()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = RenderReceipt();

        cut.WaitForAssertion(() => module.VerifyInvoke("activateDialog", 1));
        JSInterop.VerifyNotInvoke("deactivateDialog");



        cut.Render(p => p.Add(c => c.Sale, (SaleResponse?)null));

        cut.WaitForAssertion(() => module.VerifyInvoke("deactivateDialog", 1));
    }
}
