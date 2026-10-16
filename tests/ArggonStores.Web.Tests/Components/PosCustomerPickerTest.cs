using ArggonStores.Shared.Customers;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>story-pos-customer-picker: default Consumidor Final, debounced search, keyboard selection.</summary>
public class PosCustomerPickerTest : BunitContext
{
    private readonly Mock<IStoreCustomerService> _service = new();
    private readonly PosCustomerState _state = new();
    private static readonly StoreCustomerLookupDto Lucia = new() { Id = Guid.NewGuid(), FullName = "Lucía Fernández", DocumentNumber = "27-30123456-4", Phone = "11 4444-5555" };
    private static readonly StoreCustomerLookupDto Luis = new() { Id = Guid.NewGuid(), FullName = "Luis Paz" };

    public PosCustomerPickerTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IPosCustomerState>(_state);
        Services.AddSingleton(_service.Object);
        _service.Setup(s => s.LookupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([Lucia, Luis]);
    }

    private IRenderedComponent<PosCustomerPicker> RenderPicker() => Render<PosCustomerPicker>(p => p.Add(x => x.DebounceMs, 0));

    [Fact]
    public void Default_IsConsumidorFinal_WithoutAnyApiCall()
    {
        var cut = RenderPicker();
        Assert.Contains("Consumidor Final", cut.Find("[data-testid=pos-customer-current]").TextContent);
        Assert.Null(_state.Selected);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public void ShortQuery_DoesNotSearch()
    {
        var cut = RenderPicker();
        cut.Find("[data-testid=pos-customer-change]").Click();
        cut.Find("[data-testid=pos-customer-search]").Input("l");
        Assert.Contains("al menos 2", cut.Markup);
        _service.Verify(s => s.LookupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Typing_ThenEnter_SelectsFirstMatch()
    {
        var cut = RenderPicker();
        cut.Find("[data-testid=pos-customer-change]").Click();
        cut.Find("[data-testid=pos-customer-search]").Input("luc");
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=pos-customer-option]").Count));
        cut.Find("[data-testid=pos-customer-search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(Lucia.Id, _state.Selected?.Id);
        Assert.Contains("Lucía Fernández", cut.Find("[data-testid=pos-customer-current]").TextContent);
        Assert.Contains("27-30123456-4", cut.Markup);
    }

    [Fact]
    public void ArrowKeys_MoveHighlight_AndArrowUpToTopPicksConsumidorFinal()
    {
        var cut = RenderPicker();
        cut.Find("[data-testid=pos-customer-change]").Click();
        var input = cut.Find("[data-testid=pos-customer-search]");
        input.Input("lu");
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=pos-customer-option]").Count));
        cut.Find("[data-testid=pos-customer-search]").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("[data-testid=pos-customer-search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Equal(Luis.Id, _state.Selected?.Id);

        cut.Find("[data-testid=pos-customer-change]").Click();
        cut.Find("[data-testid=pos-customer-search]").Input("lu");
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=pos-customer-option]").Count));
        cut.Find("[data-testid=pos-customer-search]").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        cut.Find("[data-testid=pos-customer-search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Null(_state.Selected);
    }

    [Fact]
    public void Escape_ClosesWithoutChangingCustomer()
    {
        _state.Select(Lucia);
        var cut = RenderPicker();
        cut.Find("[data-testid=pos-customer-change]").Click();
        cut.Find("[data-testid=pos-customer-search]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll("[data-testid=pos-customer-search]"));
        Assert.Equal(Lucia.Id, _state.Selected?.Id);
    }

    [Fact]
    public void Clear_ReturnsToConsumidorFinal()
    {
        _state.Select(Lucia);
        var cut = RenderPicker();
        cut.Find("[data-testid=pos-customer-clear]").Click();
        Assert.Null(_state.Selected);
        Assert.Contains("Consumidor Final", cut.Find("[data-testid=pos-customer-current]").TextContent);
    }

    [Fact]
    public void NoMatches_ShowsVoseoMessage()
    {
        _service.Setup(s => s.LookupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var cut = RenderPicker();
        cut.Find("[data-testid=pos-customer-change]").Click();
        cut.Find("[data-testid=pos-customer-search]").Input("zz");
        cut.WaitForAssertion(() => Assert.Contains("No encontramos clientes", cut.Markup));
    }
}
