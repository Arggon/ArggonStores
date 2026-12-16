using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Moq;
using Xunit;

namespace ArggonStores.Web.Tests.Services;

public class InputSelectServiceTest
{
    private readonly Mock<IJSRuntime> _js = new();
    private readonly Mock<IJSObjectReference> _module = new();

    public InputSelectServiceTest()
    {
        _js.Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]>()))
            .ReturnsAsync(_module.Object);
    }

    [Fact]
    public async Task FocusAndSelectAsync_ImportsModuleExactlyOnce()
    {
        var service = new InputSelectService(_js.Object);
        var element = new ElementReference("id");

        await service.FocusAndSelectAsync(element);
        await service.FocusAndSelectAsync(element);

        _js.Verify(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]>()), Times.Once());
    }

    [Fact]
    public async Task DisposeAsync_DisposesCachedModule()
    {
        var service = new InputSelectService(_js.Object);
        await service.FocusAndSelectAsync(new ElementReference("id"));

        await service.DisposeAsync();

        _module.Verify(m => m.DisposeAsync(), Times.Once());
    }
}
