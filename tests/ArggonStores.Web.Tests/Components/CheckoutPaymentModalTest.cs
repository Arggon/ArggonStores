using ArggonStores.Shared.Payment;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// bUnit tests for the POS checkout card gating (spec
/// pos-mercadopago-availability — "POS UI hides card payment when the store is
/// disabled"). When the store is disabled the modal offers only Efectivo, never renders
/// the "Tarjeta (Mercado Pago)" option, and therefore never mounts the MercadoPago SDK
/// brick. When enabled the option is offered and selecting it mounts the brick.
/// </summary>
public class CheckoutPaymentModalTest : BunitContext
{
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();

    public CheckoutPaymentModalTest()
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
    }

    [Fact]
    public void Shown_RendersNamedDialog_WithStepSpecificTitle()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Seleccionar método de pago", cut.Find($"#{labelledBy}").TextContent.Trim());

        // The accessible name follows the cash step (same heading id).
        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        Assert.Equal("Pago en efectivo", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Escape_ClosesDialog()
    {
        var cancelled = false;
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.OnCancel, () => cancelled = true));

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.True(cancelled);
    }

    [Fact]
    public void DisabledStore_OffersOnlyCash_AndDoesNotMountSdk()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, false));

        Assert.Contains("Efectivo", cut.Markup);
        Assert.DoesNotContain("Tarjeta (Mercado Pago)", cut.Markup);
        Assert.DoesNotContain("pos-mercadopago-brick-container", cut.Markup);
    }

    [Fact]
    public void EnabledStore_OffersCardOption()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, true));

        Assert.Contains("Efectivo", cut.Markup);
        Assert.Contains("Tarjeta (Mercado Pago)", cut.Markup);
        Assert.DoesNotContain("pos-mercadopago-brick-container", cut.Markup);
    }

    [Fact]
    public async Task EnabledStore_SelectingCard_RaisesOnSelectCard()
    {
        var selected = false;
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, true)
            .Add(c => c.OnSelectCard, () => selected = true));

        cut.FindAll("button").First(b => b.TextContent.Contains("Tarjeta")).Click();

        Assert.True(selected);
    }

    // bug-pos-scan-out-of-stock-silent-add: a rejected submission is reported by
    // the page through SubmissionFailure and must be shown in the modal itself
    // (not only as a page-level toast), so the cashier sees which line failed.
    [Fact]
    public void CashStep_SubmissionFailure_ShowsMessageInModal()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        cut.Render(p => p.Add(c => c.SubmissionFailure,
            new CheckoutPaymentModal.PaymentSubmissionFailure(
                "Error en venta: Insufficient stock for product Apple Juice 1L.")));

        Assert.Contains("Insufficient stock for product Apple Juice 1L.", cut.Markup);
    }

    // A later failed attempt with the very same reason must be shown again: the
    // page sends a new PaymentSubmissionFailure instance per rejection.
    [Fact]
    public void CashStep_RepeatedFailure_IsShownAgain()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        cut.Render(p => p.Add(c => c.SubmissionFailure,
            new CheckoutPaymentModal.PaymentSubmissionFailure("Error en venta: boom")));
        Assert.Contains("boom", cut.Markup);

        // Dismiss the toast, then report the identical reason from a new attempt.
        cut.Find("button[aria-label='Cerrar']").Click();
        cut.WaitForAssertion(
            () => Assert.DoesNotContain("boom", cut.Markup),
            TimeSpan.FromSeconds(5));

        cut.Render(p => p.Add(c => c.SubmissionFailure,
            new CheckoutPaymentModal.PaymentSubmissionFailure("Error en venta: boom")));
        Assert.Contains("boom", cut.Markup);
    }

    // aria-disabled is an ARIA state attribute, not an HTML boolean attribute: a
    // bare bool binding renders it empty/omitted in Blazor, hiding the state from
    // assistive tech. Same bug class as ShiftBadgePopover (aria-expanded) and
    // StoreSettings (aria-checked) — the explicit "true"/"false" strings are
    // required in both states.
    [Fact]
    public void AriaDisabled_RendersExplicitTrueFalse_Strings()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        // Empty cash input: nothing valid tendered, confirm is blocked and the
        // state must be readable as "true".
        var complete = cut.FindAll("button").First(b => b.TextContent.Contains("Completar venta"));
        Assert.Equal("true", complete.GetAttribute("aria-disabled"));

        cut.Find("[data-testid='checkout-cash-input']").Input("100,5");

        // A valid amount covering the total unblocks the sale; re-found after the
        // re-render (element wrappers are not stable across renders).
        Assert.Equal("false", cut.FindAll("button")
            .First(b => b.TextContent.Contains("Completar venta"))
            .GetAttribute("aria-disabled"));
    }

    // Unified invalid-input feedback contract (spec invalid-input-feedback-144):
    // non-canonical cash text — "1.234" is thousands-grouped and never interpreted
    // as 1234 or 1.234 — is rejected visibly: the shared Input renders the message
    // with role="alert", the field carries aria-invalid linked to it via
    // aria-describedby, the raw text stays, and the sale stays blocked.
    [Fact]
    public void CashStep_NonCanonicalText_IsRejectedVisibly_RawTextPreserved_CompletionBlocked()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        cut.Find("[data-testid='checkout-cash-input']").Input("1.234");

        var input = cut.Find("[data-testid='checkout-cash-input']");
        Assert.Equal("1.234", input.GetAttribute("value"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        var error = cut.Find("span[role='alert']");
        Assert.Contains("monto válido", error.TextContent);
        Assert.Equal(error.GetAttribute("id"), input.GetAttribute("aria-describedby"));
        Assert.Equal("true", cut.FindAll("button")
            .First(b => b.TextContent.Contains("Completar venta"))
            .GetAttribute("aria-disabled"));
    }

    // task-layout-200-percent-font: at 390px/200% font the total overflowed the
    // dialog. The total scales down with the viewport; desktop padding unchanged.
    [Fact]
    public void Dialog_TotalAndPadding_AreResponsive()
    {
        var cut = Render<CheckoutPaymentModal>(p => p.Add(c => c.Show, true).Add(c => c.Total, 834.90m));

        var dialogClass = cut.Find("[role='dialog']").GetAttribute("class");
        Assert.Contains("min-w-0", dialogClass);
        Assert.Contains("sm:p-8", dialogClass);
        var total = cut.FindAll("p").First(p => p.GetAttribute("class")!.Contains("font-extrabold"));
        Assert.Contains("text-[length:min(2.25rem,11vw)]", total.GetAttribute("class"));
    }
}
