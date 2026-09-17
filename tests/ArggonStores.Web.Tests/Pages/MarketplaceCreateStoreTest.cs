using ArggonStores.Web.Pages.Marketplace;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Page-wiring coverage for <see cref="CreateStore"/> (task-issue-17, the gap that
/// hid the #299 attribute-splat regression). Pattern split: <c>ButtonTest</c> covers
/// the <see cref="Button"/> OnClick guard MECHANISM (callback suppressed while
/// <c>Disabled</c>/<c>Loading</c>); these tests cover that the PAGE wires it —
/// the submit button must feed <c>isLoading</c> into the guard's <c>Loading</c>
/// parameter, invoke <c>Submit</c> on click, and navigate to the store detail after
/// a successful registration.
/// </summary>
public class MarketplaceCreateStoreTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStoreCrudService> _storeService = new();

    public MarketplaceCreateStoreTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        Services.AddSingleton(_storeService.Object);
        Services.AddSingleton<IMarketplaceClientService>(Mock.Of<IMarketplaceClientService>());
    }

    private void SetupSuccessfulRegistration() =>
        _storeService
            .Setup(s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegisterStoreResponseDto { StoreId = Guid.NewGuid(), UserId = Guid.NewGuid() });

    private IRenderedComponent<CreateStore> RenderAndFillForm()
    {
        var cut = Render<CreateStore>();

        // The page's Input components carry no test ids; DOM order is Name,
        // Subdomain, Address, Phone (tel), Email (email), Username, Password.
        var inputs = cut.FindAll("input").ToList();
        Assert.True(inputs.Count >= 7, $"Expected 7 form inputs, found {inputs.Count}");
        inputs[0].Input("Mi Tienda");
        inputs[1].Input(Subdomain);
        inputs[2].Input("Calle Falsa 123");
        inputs[5].Input("owner");
        inputs[6].Input("Secreta123!");

        return cut;
    }

    [Fact]
    public void Render_ShowsFormHeadingsAndSubmitButton()
    {
        var cut = Render<CreateStore>();

        Assert.Contains("Crea tu Tienda", cut.Markup);
        Assert.Contains("Información de la Tienda", cut.Markup);
        Assert.Contains("Cuenta de Administrador", cut.Markup);
        Assert.Contains("Crear Tienda", cut.Find("button").TextContent);
        Assert.False(cut.Find("button").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Submit_DisabledWhileLoading_ThroughButtonOnClickGuard()
    {
        var gate = new TaskCompletionSource<RegisterStoreResponseDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _storeService
            .Setup(s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()))
            .Returns(gate.Task);

        var cut = RenderAndFillForm();

        // Click goes through the shared Button guard (task-issue-17): while the
        // submit is in flight the page must be wiring isLoading into Loading,
        // so the button renders disabled and a re-click cannot re-enter Submit.
        await cut.InvokeAsync(() => cut.Find("button").Click());

        var button = cut.Find("button");
        Assert.True(button.HasAttribute("disabled"), "submit button must be disabled while isLoading");
        _storeService.Verify(
            s => s.RegisterStoreAsync(It.IsAny<CreateStoreDto>(), It.IsAny<CancellationToken>()),
            Times.Once);

        gate.SetResult(new RegisterStoreResponseDto { StoreId = Guid.NewGuid(), UserId = Guid.NewGuid() });
        cut.WaitForAssertion(() => Assert.False(button.HasAttribute("disabled")));
    }

    [Fact]
    public void Submit_RegistersStore_AndNavigatesToStoreDetail()
    {
        SetupSuccessfulRegistration();
        var cut = RenderAndFillForm();
        var navigation = Services.GetRequiredService<NavigationManager>();

        cut.Find("button").Click();

        cut.WaitForAssertion(() =>
            Assert.EndsWith(AppRoutes.MarketplaceStoreDetail(Subdomain), navigation.Uri));
        _storeService.Verify(
            s => s.RegisterStoreAsync(
                It.Is<CreateStoreDto>(r => r.Name == "Mi Tienda" && r.Subdomain == Subdomain),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
