using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class SaleBehaviorTests
{
    private static Sale CreateSaleWithItems()
    {
        return new Sale
        {
            Items = new List<SaleItem>
            {
                new("Milk", 10.00m, 1m, 0.21m),
                new("Cheese", 5.50m, 2m, 0.10m)
            }
        };
    }

    [Fact]
    public void CalculateTotals_ComputesLineTotalsSubtotalTaxAndTotal()
    {
        var sale = CreateSaleWithItems();

        sale.CalculateTotals();

        Assert.Equal(10.00m, sale.Items.ElementAt(0).LineTotal);
        Assert.Equal(11.00m, sale.Items.ElementAt(1).LineTotal);
        Assert.Equal(21.00m, sale.SubTotal);
        Assert.Equal(3.20m, sale.TaxTotal);
        Assert.Equal(24.20m, sale.Total);
    }

    [Fact]
    public void Complete_WithInsufficientCash_ThrowsAndDoesNotChangeState()
    {
        var sale = CreateSaleWithItems();
        sale.CalculateTotals();

        var ex = Assert.Throws<DomainValidationException>(() => sale.Complete(PaymentMethod.Cash, 20m));

        Assert.Equal("Cash tendered is insufficient.", ex.Message);
        Assert.Equal(0m, sale.CashTendered);
        Assert.Equal(0m, sale.ChangeGiven);
        Assert.Equal(PaymentMethod.Cash, sale.PaymentMethod);
    }

    [Fact]
    public void Complete_WithSufficientCash_SetsChangeGiven()
    {
        var sale = CreateSaleWithItems();
        sale.CalculateTotals();

        sale.Complete(PaymentMethod.Cash, 30m);

        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal(PaymentMethod.Cash, sale.PaymentMethod);
        Assert.Equal(30.00m, sale.CashTendered);
        Assert.Equal(5.80m, sale.ChangeGiven);
    }

    [Fact]
    public void Complete_WithCashEqualToTotal_SetsZeroChange()
    {
        var sale = CreateSaleWithItems();
        sale.CalculateTotals();

        sale.Complete(PaymentMethod.Cash, 24.20m);

        Assert.Equal(PaymentMethod.Cash, sale.PaymentMethod);
        Assert.Equal(0.00m, sale.ChangeGiven);
    }

    [Fact]
    public void Complete_WithCardPayment_IgnoresTenderedAndSetsNoChange()
    {
        var sale = CreateSaleWithItems();
        sale.CalculateTotals();

        sale.Complete(PaymentMethod.Card, 0m);

        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal(PaymentMethod.Card, sale.PaymentMethod);
        Assert.Equal(0m, sale.CashTendered);
        Assert.Equal(0m, sale.ChangeGiven);
    }

    [Fact]
    public void Complete_WithCardPaymentAndNonZeroTendered_SetsZeroChange()
    {
        var sale = CreateSaleWithItems();
        sale.CalculateTotals();

        sale.Complete(PaymentMethod.Card, 50m);

        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal(PaymentMethod.Card, sale.PaymentMethod);
        Assert.Equal(50.00m, sale.CashTendered);
        Assert.Equal(0m, sale.ChangeGiven);
    }

    [Fact]
    public void Void_OnCompletedSale_SetsVoided()
    {
        var sale = CreateSaleWithItems();
        sale.CalculateTotals();
        sale.Complete(PaymentMethod.Cash, 30m);

        sale.Void();

        Assert.Equal(SaleStatus.Voided, sale.Status);
    }

    [Fact]
    public void Void_OnNonCompletedSale_ThrowsAndStatusUnchanged()
    {
        var sale = new Sale(SaleStatus.Voided);

        var ex = Assert.Throws<DomainValidationException>(() => sale.Void());

        Assert.Equal("Only completed sales can be voided.", ex.Message);
        Assert.Equal(SaleStatus.Voided, sale.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SaleItem_NonPositiveQuantity_Throws(decimal quantity)
    {
        var ex = Assert.Throws<DomainValidationException>(() =>
            new SaleItem(Guid.NewGuid(), Guid.NewGuid(), "Milk", "1234567890", 10m, quantity, 0.21m));

        Assert.Equal("Quantity must be greater than zero.", ex.Message);
    }

    [Fact]
    public void SaleItem_ValidQuantity_AssignsValues()
    {
        var item = new SaleItem(Guid.NewGuid(), Guid.NewGuid(), "Milk", "1234567890", 10m, 2m, 0.21m);

        Assert.Equal(2m, item.Quantity);
        Assert.Equal("Milk", item.ProductName);
    }
}
