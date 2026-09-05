using ArggonStores.Web.Components.Inventory;

namespace ArggonStores.Web.Tests.Components;

public class InventoryDeleteConfirmationTest : BunitContext
{
    [Fact]
    public void Renders_WhenIsOpen_IsTrue()
    {
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true));

        Assert.Contains("Eliminarás este producto", cut.Markup);
    }

    [Fact]
    public void Hidden_WhenIsOpen_IsFalse()
    {
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, false));

        Assert.DoesNotContain("Eliminarás este producto", cut.Markup);
    }

    [Fact]
    public void ShowsConfirmAndCancelButtons()
    {
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true));

        Assert.Contains("Eliminar", cut.Markup);
        Assert.Contains("Cancelar", cut.Markup);
    }

    [Fact]
    public void ClickingConfirm_FiresOnConfirmDelete()
    {
        bool confirmed = false;
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnConfirmDelete, EventCallback.Factory.Create(this, () => confirmed = true)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Eliminar")).Click();

        Assert.True(confirmed);
    }

    [Fact]
    public void ClickingCancel_FiresOnClose()
    {
        bool closed = false;
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Cancelar")).Click();

        Assert.True(closed);
    }
}
