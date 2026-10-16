using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class SaleCustomerAssignmentTests
{
    private static Sale NewSale(Guid storeId) => new(Guid.NewGuid(), Guid.NewGuid(), storeId, "R-1", Guid.NewGuid(), "Cajero", 10m, 0m, 10m, 10m, 0m, ArggonStores.Domain.Enums.SaleStatus.Completed, DateTime.UtcNow, null, null);

    [Fact]
    public void AssignCustomer_SameStore_SnapshotsNameAndDocument()
    {
        var store = Guid.NewGuid();
        var sale = NewSale(store);
        var c = new StoreCustomer(Guid.NewGuid(), store, "Lucía", "27-30123456-4", null, null, null);
        sale.AssignCustomer(c);
        Assert.Equal(c.Id, sale.CustomerId);
        Assert.Equal("Lucía", sale.CustomerName);
        Assert.Equal("27-30123456-4", sale.CustomerDocument);
    }

    [Fact]
    public void AssignCustomer_OtherStore_Throws()
    {
        var sale = NewSale(Guid.NewGuid());
        var c = new StoreCustomer(Guid.NewGuid(), Guid.NewGuid(), "Lucía", null, null, null, null);
        Assert.Throws<DomainValidationException>(() => sale.AssignCustomer(c));
        Assert.Null(sale.CustomerId);
    }

    [Fact]
    public void ReceiptLines_ConsumidorFinal_PrintsNothing()
    {
        Assert.Empty(ReceiptCustomerLines.Build(null, null));
        Assert.Empty(ReceiptCustomerLines.Build("  ", "20123456"));
    }

    [Fact]
    public void ReceiptLines_NamedCustomer_PrintsNameAndDocument()
    {
        var lines = ReceiptCustomerLines.Build("Lucía", "27-30123456-4");
        Assert.Equal(2, lines.Count);
        Assert.Contains("Lucía", lines[0].Value);
        Assert.Contains("27-30123456-4", lines[1].Value);
        Assert.Single(ReceiptCustomerLines.Build("Lucía", null));
    }
}
