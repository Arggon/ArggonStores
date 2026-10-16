using ArggonStores.Shared.Customers;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class CustomersPageTest : BunitContext
{
    private readonly Mock<IStoreCustomerService> _service = new();

    public CustomersPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_service.Object);
    }

    [Fact]
    public void RendersCustomers_WithArgentineMoneyFormat()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreCustomerDto { Id = Guid.NewGuid(), FullName = "María Gómez", Email = "maria@example.com", OrderCount = 3, TotalSpent = 12345.5m }]);

        var cut = Render<Customers>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=customer-row]")));
        Assert.Contains("María Gómez", cut.Markup);
        Assert.Contains("$12.345,50", cut.Markup);
    }

    [Fact]
    public void EmptyList_ShowsVoseoEmptyState()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var cut = Render<Customers>();
        cut.WaitForAssertion(() => Assert.Contains("Todavía no tenés clientes", cut.Markup));
    }

    [Fact]
    public void Create_SendsRequest_AndReloads()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _service.Setup(s => s.CreateAsync(It.IsAny<SaveStoreCustomerRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreCustomerDto { Id = Guid.NewGuid(), FullName = "Juan" });
        var cut = Render<Customers>();

        cut.Find("[data-testid=customers-new]").Click();
        cut.Find("[data-testid=customer-name]").Change("Juan");
        cut.Find("[data-testid=customer-save]").Click();

        cut.WaitForAssertion(() => _service.Verify(s => s.CreateAsync(It.Is<SaveStoreCustomerRequest>(r => r.FullName == "Juan"), It.IsAny<CancellationToken>()), Times.Once));
        _service.Verify(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.AtLeast(2));
    }

    [Fact]
    public void Save_WithoutName_ShowsError_AndDoesNotCallApi()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var cut = Render<Customers>();
        cut.Find("[data-testid=customers-new]").Click();
        cut.Find("[data-testid=customer-save]").Click();
        Assert.Contains("Ingresá el nombre del cliente.", cut.Find("[data-testid=customer-form-error]").TextContent);
        _service.Verify(s => s.CreateAsync(It.IsAny<SaveStoreCustomerRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
