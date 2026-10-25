using System.Reflection;

using AngleSharp.Dom;

using ArggonStores.Web.Components.Storefront;

using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Storefront weight-entry modal. Dialog semantics (role=dialog/aria-modal, an
/// accessible name, focus move-in/restore, Tab trap, Escape even when focus rests
/// outside the panel, scroll lock) are composed from the UI/ModalDialog primitive
/// (bug-weight-modal-focus-and-escape) instead of hand-rolled key handling; their
/// full regression coverage lives in ModalDialogTest/ModalSheetTest. The tests here
/// pin the composition: the semantics actually render, the trap activates and
/// releases with the modal, and every close path (panel Escape, document-level
/// Escape, backdrop, Cancelar) cancels without confirming.
/// </summary>
public class StorefrontWeightModalTest : BunitContext
{
    public StorefrontWeightModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/modalDialog.js");
    }

    private IRenderedComponent<StorefrontWeightModal> RenderModal(
        decimal maxWeight = 5m,
        decimal price = 10m,
        Action<decimal>? onConfirm = null,
        Action? onCancel = null,
        bool taxesEnabled = false,
        decimal taxRate = 0.13m)
    {
        return Render<StorefrontWeightModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.TaxesEnabled, taxesEnabled)
            .Add(c => c.Product, MakeProduct(price: price, unitType: "Weight", availableStock: 5m, taxRate: taxRate))
            .Add(c => c.MaxWeight, maxWeight)
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<decimal>(this, d => onConfirm?.Invoke(d)))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => onCancel?.Invoke())));
    }

    private static void SetDraftQuantity(IRenderedComponent<StorefrontWeightModal> cut, decimal value)
    {
        var field = typeof(StorefrontWeightModal)
            .GetField("_quantity", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        field!.SetValue(cut.Instance, value);
        cut.Render();
    }

    [Fact]
    public void WithTaxesEnabled_PriceAndSubtotal_IncludeIva()
    {
        // bug-storefront-prices-exclude-iva: 10 net at 21% → $12,10/kg; 1.5 kg → 15 * 1.21 = $18,15,
        // the same amount the cart line shows (net * qty * (1 + rate), rounded once).
        var cut = RenderModal(maxWeight: 5m, price: 10m, taxesEnabled: true, taxRate: 0.21m);

        Assert.Contains("$12,10/kg", cut.Markup);

        EnterWeight(cut, "1.5");

        Assert.Contains("$18,15", cut.Find("[data-testid='storefront-weight-modal-subtotal']").TextContent);
    }

    [Fact]
    public void Renders_Price_Stock_AndSubtotalForEnteredWeight()
    {
        var cut = RenderModal(maxWeight: 5m, price: 10m);

        Assert.Contains("$10,00/kg", cut.Markup);
        Assert.Contains("Disponible: 5 kg", cut.Markup);

        EnterWeight(cut, "1.5");

        Assert.Contains("value=\"1.5\"", cut.Markup);
        Assert.Contains("$15,00", cut.Find("[data-testid='storefront-weight-modal-subtotal']").TextContent);
    }

    [Fact]
    public void Confirm_InvokesOnConfirmWithEnteredWeight()
    {
        decimal? confirmed = null;
        var cut = RenderModal(maxWeight: 5m, price: 10m, onConfirm: d => confirmed = d);

        EnterWeight(cut, "1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        Assert.Equal(1.5m, confirmed);
    }

    // The stepper clamps typed/button values at StepperMax (= Math.Max(MaxWeight, 0.01m)),
    // so entering a quantity above MaxWeight is unreachable through the real UI: the input
    // and + button can never commit a value greater than Max. The validation branch
    // (_quantity > MaxWeight) is defensive only — it guards a direct Confirm call against
    // racing a MaxWeight that shrank after render. Reflection is the only way to exercise
    // it without a UI path.
    [Fact]
    public void OverStockConfirm_ShowsValidation_AndDoesNotAdd()
    {
        decimal? confirmed = null;
        var cut = RenderModal(maxWeight: 5m, price: 10m, onConfirm: d => confirmed = d);

        SetDraftQuantity(cut, 6m);

        Assert.Contains("Stock insuficiente. Disponible: 5 kg", cut.Markup);
        Assert.NotNull(cut.Find("[data-testid='storefront-weight-modal-confirm']").GetAttribute("disabled"));

        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        Assert.Null(confirmed);
    }

    [Fact]
    public void Cancel_IsANoOp()
    {
        decimal? confirmed = null;
        var cancelled = false;
        var cut = RenderModal(maxWeight: 5m, price: 10m, onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        EnterWeight(cut, "3");
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Cancelar").Click();

        Assert.True(cancelled);
        Assert.Null(confirmed);
    }

    // --- Dialog semantics (composition of UI/ModalDialog) ---------------------

    [Fact]
    public void Shown_RendersDialogSemantics_WithProductNameAsTitle()
    {
        var cut = RenderModal();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Manzanas", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = RenderModal();

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(c => c.Show, false));

        module.VerifyInvoke("deactivateDialog");
    }

    // Escape must close the modal regardless of the focused element: when focus
    // rests on the body (the reported repro — opening the modal never moved focus
    // in), the in-panel keydown handler never fires; js/modalDialog.js's
    // document-level listener calls back into ModalDialog.OnEscape instead.
    // InvokeAsync: the callback lands on the owning component's renderer
    // dispatcher (the browser delivers it that way too).
    [Fact]
    public async Task Escape_FromDocumentListener_Cancels_WithoutConfirming()
    {
        decimal? confirmed = null;
        var cancelled = false;
        var cut = RenderModal(onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.True(cancelled);
        Assert.Null(confirmed);
    }

    [Fact]
    public void BackdropClick_Cancels()
    {
        var cancelled = false;
        var cut = RenderModal(onCancel: () => cancelled = true);

        cut.Find(".backdrop-blur-md").Click();

        Assert.True(cancelled);
    }

    // Clicks inside the panel must not bubble to the overlay's backdrop handler:
    // ModalDialog stops propagation on the panel, so interacting with anything in
    // the dialog body never dismisses the modal. Clicking the stepper's "+" is the
    // real-world case (handler runs, subtotal updates, propagation stops at the
    // panel); bUnit cannot click the panel itself since it carries only
    // stopPropagation, no onclick of its own.
    [Fact]
    public void PanelClick_DoesNotCancel()
    {
        decimal? confirmed = null;
        var cancelled = false;
        var cut = RenderModal(maxWeight: 5m, price: 10m, onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        var input = cut.Find("#storefront-weight-input");
        var wrapper = input.ParentElement!.ParentElement!;
        var plusButton = wrapper.Children.Where(c => c.TagName == "BUTTON").Last();
        plusButton.Click();

        cut.WaitForAssertion(() =>
            Assert.Contains("$1,10", cut.Find("[data-testid='storefront-weight-modal-subtotal']").TextContent));
        Assert.False(cancelled);
        Assert.Null(confirmed);
    }

    [Fact]
    public void EscapeKey_InvokesOnCancel_WithoutConfirming()
    {
        decimal? confirmed = null;
        var cancelled = false;
        var cut = RenderModal(onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        cut.Find("[data-testid='storefront-weight-modal']").KeyDown("Escape");

        Assert.True(cancelled);
        Assert.Null(confirmed);
    }

    [Fact]
    public void Hidden_WhenShowIsFalse()
    {
        var cut = Render<StorefrontWeightModal>(p => p
            .Add(c => c.Show, false)
            .Add(c => c.Product, MakeProduct(unitType: "Weight", availableStock: 5m))
            .Add(c => c.MaxWeight, 5m));

        Assert.DoesNotContain("storefront-weight-modal", cut.Markup);
    }

    [Fact]
    public void Footer_WrapsInsteadOfFixedColumns_AndKeepsTabOrder()
    {
        // #921: at 200% text on 360/412px the fixed two-column footer and the nowrap
        // subtotal row overflowed. Both rows must be wrapping flex rows with intrinsic
        // (rem) sizing, buttons keep a 44px minimum height, Confirmar is shown first
        // when stacked (wrap-reverse) and the DOM/tab order stays Cancelar -> Confirmar.
        var cut = RenderModal();

        var row = cut.Find("[data-testid='storefront-weight-modal-subtotal-row']");
        Assert.Contains("flex-wrap", row.ClassList);
        Assert.All(row.Children, c => Assert.Contains("min-w-0", c.ClassList));

        var actions = cut.Find("[data-testid='storefront-weight-modal-actions']");
        Assert.Contains("flex-wrap-reverse", actions.ClassList);
        Assert.DoesNotContain("grid-cols-2", actions.ClassList);
        var buttons = actions.QuerySelectorAll("button");
        Assert.Equal(2, buttons.Length);
        Assert.Equal("Cancelar", buttons[0].TextContent.Trim());
        Assert.Equal("storefront-weight-modal-confirm", buttons[1].GetAttribute("data-testid"));
        Assert.All(buttons, b =>
        {
            Assert.Contains("min-h-11", b.ClassList);
            Assert.Contains("grow", b.ClassList);
            Assert.Contains("basis-32", b.ClassList);
        });
    }
}
