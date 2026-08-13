using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Tests.Domain;

public class PriceTests
{
    [Fact]
    public void Price_Zero_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Price(0m));
    }

    [Fact]
    public void Price_Negative_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Price(-1m));
    }

    [Fact]
    public void Price_Positive_AcceptsAndExposesValue()
    {
        var price = new Price(19.99m);

        Assert.Equal(19.99m, price.Value);
    }
}

public class TaxRateTests
{
    [Fact]
    public void TaxRate_Negative_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new TaxRate(-0.1m));
    }

    [Fact]
    public void TaxRate_GreaterThanOne_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new TaxRate(1.01m));
    }

    [Fact]
    public void TaxRate_Zero_AcceptsAndExposesValue()
    {
        var taxRate = new TaxRate(0m);

        Assert.Equal(0m, taxRate.Value);
    }

    [Fact]
    public void TaxRate_0_21_AcceptsAndExposesValue()
    {
        var taxRate = new TaxRate(0.21m);

        Assert.Equal(0.21m, taxRate.Value);
    }

    [Fact]
    public void TaxRate_One_AcceptsAndExposesValue()
    {
        var taxRate = new TaxRate(1m);

        Assert.Equal(1m, taxRate.Value);
    }
}

public class QuantityTests
{
    [Fact]
    public void Quantity_Zero_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Quantity(0m));
    }

    [Fact]
    public void Quantity_Negative_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Quantity(-2m));
    }

    [Fact]
    public void Quantity_Positive_AcceptsAndExposesValue()
    {
        var quantity = new Quantity(3.5m);

        Assert.Equal(3.5m, quantity.Value);
    }
}
