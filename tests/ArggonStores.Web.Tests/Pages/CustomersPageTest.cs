using ArggonStores.Shared.Customers;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class CustomersPageTest : BunitContext
{
    private readonly Mock<IStoreCustomerService> _service = new();
    private readonly Mock<IStoreAccessState> _storeAccess = new();

    public CustomersPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        // 973 S2b follow-up: customer writes are CatalogMutate; default full caps.
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(true);
        Services.AddSingleton(_service.Object);
        Services.AddSingleton(_storeAccess.Object);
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
        // Allowed stores still get the invitation to the visible create button.
        Assert.Contains("Agregá tu primer cliente con «Nuevo cliente».", cut.Markup);
    }

    [Fact]
    public void ReadOnly_EmptyState_DoesNotInviteTheHiddenCreateButton()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var cut = Render<Customers>();

        cut.WaitForAssertion(() => Assert.Contains("Cuando agregues tu primer cliente, va a aparecer acá.", cut.Markup));
        Assert.DoesNotContain("Agregá tu primer cliente con «Nuevo cliente».", cut.Markup);
    }

    // 973 S2b follow-up: no customer write affordances in read-only states.
    [Fact]
    public void ReadOnly_HidesCustomerMutateAffordances()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreCustomerDto { Id = Guid.NewGuid(), FullName = "María Gómez", Email = "maria@example.com" }]);

        var cut = Render<Customers>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=customer-row]")));
        Assert.Empty(cut.FindAll("[data-testid=customers-new]"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.GetAttribute("title") == "Editar");
        Assert.DoesNotContain(cut.FindAll("button"), b => b.GetAttribute("title") == "Eliminar");
        // The read-only history view stays reachable.
        Assert.Single(cut.FindAll("[data-testid=customer-history-open]"));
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

    [Fact]
    public void Purchases_CombineCounterAndOnline_AndHistoryShowsBothChannels()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreCustomerDto { Id = id, FullName = "Lucía", OrderCount = 1, CounterSaleCount = 2, TotalSpent = 3000m }]);
        _service.Setup(s => s.GetHistoryAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new StoreCustomerHistoryItem { CreatedAt = DateTime.UtcNow, Channel = "Mostrador", Reference = "0001-000045", Total = 1500m, Status = "Completada" },
            new StoreCustomerHistoryItem { CreatedAt = DateTime.UtcNow.AddDays(-1), Channel = "Online", Reference = "#AB12CD34", Total = 1500m, Status = "Pagado" },
        ]);

        var cut = Render<Customers>();
        cut.WaitForAssertion(() => Assert.Equal("3", cut.Find("[data-testid=customer-purchases]").TextContent.Trim()));
        Assert.DoesNotContain("no se asocian a un cliente", cut.Markup);

        cut.Find("[data-testid=customer-history-open]").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=customer-history-row]").Count));
        Assert.Contains("Mostrador", cut.Markup);
        Assert.Contains("0001-000045", cut.Markup);
        Assert.Contains("#AB12CD34", cut.Markup);
    }

    [Fact]
    public void History_Empty_ShowsMessage()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([new StoreCustomerDto { Id = id, FullName = "Ana" }]);
        _service.Setup(s => s.GetHistoryAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var cut = Render<Customers>();
        cut.WaitForAssertion(() => cut.Find("[data-testid=customer-history-open]").Click());
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=customer-history-empty]")));
    }
}
