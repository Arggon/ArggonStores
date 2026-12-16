using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace ArggonStores.Web.Tests.Components.Inventory;

public class InventoryDescriptionModalFocusTest : TestContext
{
    [Fact]
    public void OpenModal_RequestsFocusThroughServiceSubstitute()
    {
        var service = new Mock<IInputSelectService>();
        Services.AddSingleton(service.Object);

        RenderComponent<InventoryDescriptionModal>(parameters => parameters
            .Add(p => p.IsOpen, true)
            .Add(p => p.Description, "desc"));

        service.Verify(s => s.FocusAndSelectAsync(It.IsAny<ElementReference>(), It.IsAny<CancellationToken>()), Times.Once());
    }
}
