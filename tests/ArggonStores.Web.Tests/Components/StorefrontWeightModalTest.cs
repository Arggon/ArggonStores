using System.Reflection;

using AngleSharp.Dom;

using ArggonStores.Web.Components.Storefront;

namespace ArggonStores.Web.Tests.Components;

public class StorefrontWeightModalTest : BunitContext
{
    private static StorefrontProductDto MakeWeightProduct(decimal price = 10m)
        => new()
        {
            Id = Guid.NewGuid(),
            Name = "Manzanas",
            Barcode = "123456",
            UnitType = "Weight",
            Price = price,
            TaxRate = 0.13m,
            InStock = true,
            AvailableStock = 5m,
        };

    private IRenderedComponent<StorefrontWeightModal> RenderModal(
        decimal maxWeight = 5m,
        decimal price = 10m,
        Action<decimal>? onConfirm = null,
        Action? onCancel = null)
    {
        return Render<StorefrontWeightModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, MakeWeightProduct(price))
            .Add(c => c.MaxWeight, maxWeight)
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<decimal>(this, d => onConfirm?.Invoke(d)))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => onCancel?.Invoke())));
    }

    private static void EnterWeight(IRenderedComponent<StorefrontWeightModal> cut, string weight)
        => cut.Find("#storefront-weight-input").Change(weight);

    private static void SetDraftQuantity(IRenderedComponent<StorefrontWeightModal> cut, decimal value)
    {
        var field = typeof(StorefrontWeightModal)
            .GetField("_quantity", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        field!.SetValue(cut.Instance, value);
        cut.Render();
    }

    [Fact]
    public void Renders_Price_Stock_AndSubtotalForEnteredWeight()
    {
        var cut = RenderModal(maxWeight: 5m, price: 10m);

        Assert.Contains("$10.00/kg", cut.Markup);
        Assert.Contains("Disponible: 5 kg", cut.Markup);

        EnterWeight(cut, "1.5");

        Assert.Contains("value=\"1.5\"", cut.Markup);
        Assert.Contains("$15.00", cut.Find("[data-testid='storefront-weight-modal-subtotal']").TextContent);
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

    // The stepper clamps typed/button values at StepperMax (= Math.Max(MaxWeight, 0.1m)),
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
            .Add(c => c.Product, MakeWeightProduct())
            .Add(c => c.MaxWeight, 5m));

        Assert.DoesNotContain("storefront-weight-modal", cut.Markup);
    }
}
