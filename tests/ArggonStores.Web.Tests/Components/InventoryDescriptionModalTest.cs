using ArggonStores.Web.Components.Inventory;

namespace ArggonStores.Web.Tests.Components;

public class InventoryDescriptionModalTest : BunitContext
{
    public InventoryDescriptionModalTest()
    {
        // The modal now focuses+selects the textarea via ./js/inputSelect.js interop
        // (replacing the legacy inline onfocus attribute). Loose mode lets the
        // dynamic module import no-op under bUnit.
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Renders_WhenIsOpen_IsTrue()
    {
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true));

        Assert.Contains("Descripción", cut.Markup);
    }

    [Fact]
    public void Textarea_DoesNotRenderLiteralOnfocusAttribute()
    {
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true));

        Assert.DoesNotContain("onfocus=", cut.Markup);
    }

    [Fact]
    public void DisplaysInitialDescription()
    {
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Description, "Test description"));

        Assert.Contains("Test description", cut.Markup);
    }

    [Fact]
    public void ClickingSave_FiresOnDescriptionSaved()
    {
        string? savedText = null;
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Description, "Original")
            .Add(c => c.OnDescriptionSaved, EventCallback.Factory.Create<string>(this, t => savedText = t)));

        cut.Find("textarea").Change("Updated description");
        cut.FindAll("button").First(b => b.TextContent.Contains("Guardar")).Click();

        Assert.Equal("Updated description", savedText);
    }

    [Fact]
    public void ClickingCancel_FiresOnClose()
    {
        bool closed = false;
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Cancelar")).Click();

        Assert.True(closed);
    }
}
