using ArggonStores.Shared.Account;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Saved-address selector at checkout (openspec add-customer-checkout-profile, task 2.3):
/// renders saved addresses, selection fills the order, and the explicit save action
/// persists the address through the address service and refreshes the list.
/// </summary>
public class AddressSelectorTest : BunitContext
{
    private readonly Mock<IAddressService> _addressService = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();

    private static readonly CustomerAddressDto Home = new()
    {
        Id = Guid.NewGuid(),
        Label = "Casa",
        Line1 = "Av Siempre Viva 123",
        Line2 = "Dpto 4",
        City = "Lima",
        StateOrProvince = "Lima",
        PostalCode = "15001",
        IsDefault = true
    };

    private static readonly CustomerAddressDto Work = new()
    {
        Id = Guid.NewGuid(),
        Label = "Trabajo",
        Line1 = "Jr Unión 456",
        City = "Lima",
        StateOrProvince = "Lima",
        PostalCode = "15002",
        IsDefault = false
    };

    public AddressSelectorTest()
    {
        Services.AddSingleton(_addressService.Object);
        Services.AddSingleton(_customerSession.Object);
    }

    private void SetupAddresses(params CustomerAddressDto[] addresses)
    {
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(addresses.ToList().AsReadOnly());
    }

    private IRenderedComponent<AddressSelector> RenderWith(
        Func<CustomerAddressDto, Task>? onSelected = null,
        CustomerAddressRequest? current = null)
    {
        return Render<AddressSelector>(p =>
        {
            if (onSelected != null)
                p.Add(x => x.OnAddressSelected, EventCallback.Factory.Create<CustomerAddressDto>(this, onSelected));
            if (current != null)
                p.Add(x => x.CurrentAddress, current);
        });
    }

    [Fact]
    public void Renders_SavedAddresses_WithDefaultSelected()
    {
        SetupAddresses(Work, Home);

        CustomerAddressDto? selected = null;
        var cut = RenderWith(onSelected: a => { selected = a; return Task.CompletedTask; });

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-option-{Home.Id}']")));
        Assert.NotNull(cut.Find($"[data-testid='address-option-{Work.Id}']"));
        Assert.Contains("Predeterminada", cut.Markup);
        // Default address drives the initial selection (design D2).
        Assert.Equal(Home.Id, selected?.Id);
    }

    [Fact]
    public void SelectingAddress_RaisesOnAddressSelected_WithItsValues()
    {
        SetupAddresses(Home, Work);

        CustomerAddressDto? selected = null;
        var cut = RenderWith(onSelected: a => { selected = a; return Task.CompletedTask; });
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-option-{Work.Id}']")));

        cut.Find($"[data-testid='address-option-{Work.Id}'] input").Change(true);

        Assert.Equal(Work.Id, selected?.Id);
        Assert.Equal("Jr Unión 456", selected?.Line1);
    }

    [Fact]
    public void SaveAddress_CallsAddressService_AndRefreshesList()
    {
        var addresses = new List<CustomerAddressDto>();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => addresses.ToList().AsReadOnly());
        var created = new CustomerAddressDto { Id = Guid.NewGuid(), Label = "Casa", Line1 = "Av Nueva 1", City = "Lima", StateOrProvince = "Lima", IsDefault = false };
        _addressService
            .Setup(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .Callback(() => addresses.Add(created))
            .ReturnsAsync(created);

        var cut = RenderWith(current: new CustomerAddressRequest
        {
            Label = "Casa",
            Line1 = "Av Nueva 1",
            City = "Lima",
            StateOrProvince = "Lima",
            PostalCode = "15001"
        });
        cut.WaitForAssertion(() => Assert.Contains("no tienes direcciones", cut.Markup, StringComparison.OrdinalIgnoreCase));

        cut.Find("[data-testid='address-save-checkbox']").Change(true);
        cut.Find("[data-testid='address-save-label']").Input("Casa");
        cut.Find("[data-testid='address-save-button']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-option-{created.Id}']")));
        _addressService.Verify(s => s.CreateAsync(
            It.Is<CustomerAddressRequest>(r => r.Line1 == "Av Nueva 1" && r.Label == "Casa" && r.PostalCode == "15001"),
            It.IsAny<CancellationToken>()), Times.Once);
        // The server forces the first saved address to be the default (review fix):
        // no extra client-side SetDefault call is made.
        _addressService.Verify(s => s.SetDefaultAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void SaveFirstAddress_DoesNotIssueExtraSetDefault_ServerForcesDefault()
    {
        // Review fix: the server forces the first saved address to be the default
        // (design D2), so saving into an empty address book must not trigger a
        // redundant client-side SetDefaultAsync.
        var addresses = new List<CustomerAddressDto>();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => addresses.ToList().AsReadOnly());
        var created = new CustomerAddressDto { Id = Guid.NewGuid(), Label = "Casa", Line1 = "Av Nueva 1", City = "Lima", StateOrProvince = "Lima", IsDefault = true };
        _addressService
            .Setup(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .Callback(() => addresses.Add(created))
            .ReturnsAsync(created);

        var cut = RenderWith(current: new CustomerAddressRequest
        {
            Label = "Casa",
            Line1 = "Av Nueva 1",
            City = "Lima",
            StateOrProvince = "Lima"
        });
        cut.WaitForAssertion(() => Assert.Contains("no tienes direcciones", cut.Markup, StringComparison.OrdinalIgnoreCase));

        cut.Find("[data-testid='address-save-checkbox']").Change(true);
        cut.Find("[data-testid='address-save-button']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-option-{created.Id}']")));
        _addressService.Verify(s => s.SetDefaultAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void SaveAddress_WhenBookNotEmpty_DoesNotAutoSetDefault()
    {
        var addresses = new List<CustomerAddressDto> { Home };
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => addresses.ToList().AsReadOnly());
        var created = new CustomerAddressDto { Id = Guid.NewGuid(), Label = "Playa", Line1 = "Av Costa 9", City = "Lima", StateOrProvince = "Lima", IsDefault = false };
        _addressService
            .Setup(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .Callback(() => addresses.Add(created))
            .ReturnsAsync(created);

        var cut = RenderWith(current: new CustomerAddressRequest
        {
            Label = "Playa",
            Line1 = "Av Costa 9",
            City = "Lima",
            StateOrProvince = "Lima"
        });
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-option-{Home.Id}']")));

        cut.Find("[data-testid='address-save-checkbox']").Change(true);
        cut.Find("[data-testid='address-save-button']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"[data-testid='address-option-{created.Id}']")));
        // Only the first saved address becomes default automatically.
        _addressService.Verify(s => s.SetDefaultAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void SaveFailure_ShowsError_AndKeepsList()
    {
        SetupAddresses();
        _addressService
            .Setup(s => s.CreateAsync(It.IsAny<CustomerAddressRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var cut = RenderWith();
        cut.WaitForAssertion(() => Assert.Contains("no tienes direcciones", cut.Markup, StringComparison.OrdinalIgnoreCase));

        cut.Find("[data-testid='address-save-checkbox']").Change(true);
        cut.Find("[data-testid='address-save-button']").Click();

        cut.WaitForAssertion(() => Assert.Contains("No se pudo guardar la dirección", cut.Markup));
        _addressService.Verify(s => s.SetDefaultAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void EmptyBook_ShowsHint()
    {
        SetupAddresses();
        var cut = RenderWith();

        cut.WaitForAssertion(() =>
            Assert.Contains("Aún no tienes direcciones guardadas", cut.Markup, StringComparison.Ordinal));
    }
}
