using ArggonStores.Web.Components;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Receipt surface tests. Print and PDF state are deliberately separate
/// (bug-pos-thermal-print-retry): a thermal-print failure must keep the
/// receipt PDF visible, show its own print error banner, and its
/// "Reintentar" (receipt-print-retry) must re-invoke the print service —
/// never the PDF load — while the PDF branch's "Reintentar"
/// (receipt-pdf-retry) keeps reloading the PDF.
/// </summary>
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

        // The PDF module import must resolve so the receipt view renders
        // (pdfUrl != null keeps the container un-hidden). The component passes
        // the exact byte array returned by the IApiClient mock, so an
        // exact-arguments setup matches.
        JSInterop
            .SetupModule("./js/receipt-pdf.js")
            .Setup<string>("createPdfBlobUrl", PdfBytes)
            .SetResult("blob:mock-receipt");

        // A non-empty PDF body means LoadPdfAsync succeeds without touching
        // the error path.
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

        // The receipt PDF view is only un-hidden once the blob URL exists.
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
            // The busy flag settled: the print button is enabled again.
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
        // Verify badge variant is secondary (Tarjeta)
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
        // The PDF error branch must NOT be hijacked by the print failure.
        Assert.Empty(cut.FindAll("[data-testid='receipt-pdf-error']"));
        // The receipt PDF view stays rendered (container not hidden).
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
        // The retry hit the print service, NOT the PDF endpoint.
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
        // Empty body drives the PDF error branch without an exception.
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

    // --- Dialog semantics (direct-drive of js/modalDialog.js) ------------------
    // task-adopt-modal-dialog-in-remaining-overlays: the receipt is a modal
    // takeover in every host (after-sale, preview, sidebar, reprint), so while a
    // sale is shown it follows the ARIA APG dialog pattern through the shared
    // js/modalDialog.js activate/deactivate protocol (ManagerLayout drawer
    // precedent, PR #564 — the surface unmounts with the sale while the
    // component stays mounted). Escape is NOT part of this protocol: the
    // registry binding pinned by spec keyboard-navigation-060 stays the single
    // Escape path (no dotNetRef, no duplicate document-level key listener).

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

        // The sidebar and sales history keep <Receipt> mounted across sales:
        // clearing the sale unmounts the surface and must release the protocol.
        cut.Render(p => p.Add(c => c.Sale, (SaleResponse?)null));

        cut.WaitForAssertion(() => module.VerifyInvoke("deactivateDialog", 1));
    }
}
