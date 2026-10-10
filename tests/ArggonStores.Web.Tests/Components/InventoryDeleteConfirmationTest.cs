using ArggonStores.Web.Components.Inventory;

namespace ArggonStores.Web.Tests.Components;

public class InventoryDeleteConfirmationTest : BunitContext
{
    public InventoryDeleteConfirmationTest()
    {
        // ModalDialog imports ./js/modalDialog.js on open (trap/scroll-lock/
        // focus protocol); Loose mode lets the dynamic import no-op under bUnit.
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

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

        cut.Find("[data-testid='inventory-delete-modal-confirm']");
        cut.Find("[data-testid='inventory-delete-modal-cancel']");
    }

    [Fact]
    public void ClickingConfirm_FiresOnConfirmDelete()
    {
        bool confirmed = false;
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnConfirmDelete, EventCallback.Factory.Create(this, () => confirmed = true)));

        cut.Find("[data-testid='inventory-delete-modal-confirm']").Click();

        Assert.True(confirmed);
    }

    [Fact]
    public void ClickingCancel_FiresOnClose()
    {
        bool closed = false;
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.Find("[data-testid='inventory-delete-modal-cancel']").Click();

        Assert.True(closed);
    }

    // --- Dialog semantics (composition of UI/ModalDialog) ---------------------
    // The full ARIA APG contract (trap, focus move-in/restore, scroll lock,
    // document-level Escape) lives in ModalDialogTest; these pin the composition.
    // The surface has no title element, so its accessible name comes from
    // ModalDialog's Label.

    [Fact]
    public void Shown_RendersDialogSemantics_NamedByLabel()
    {
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.Null(dialog.GetAttribute("aria-labelledby"));
        Assert.Equal("Eliminar producto", dialog.GetAttribute("aria-label"));
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true));

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(c => c.IsOpen, false));

        module.VerifyInvoke("deactivateDialog");
    }

    [Fact]
    public async Task Escape_FromDocumentListener_Closes_WithoutConfirming()
    {
        bool closed = false;
        bool confirmed = false;
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true))
            .Add(c => c.OnConfirmDelete, EventCallback.Factory.Create(this, () => confirmed = true)));

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.True(closed);
        Assert.False(confirmed);
    }

    [Fact]
    public void BackdropClick_Closes_WithoutConfirming()
    {
        bool closed = false;
        bool confirmed = false;
        var cut = Render<InventoryDeleteConfirmation>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true))
            .Add(c => c.OnConfirmDelete, EventCallback.Factory.Create(this, () => confirmed = true)));

        cut.Find(".backdrop-blur-md").Click();

        Assert.True(closed);
        Assert.False(confirmed);
    }
}
