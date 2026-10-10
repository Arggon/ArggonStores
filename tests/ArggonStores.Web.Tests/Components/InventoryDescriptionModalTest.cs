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
        cut.Find("[data-testid='inventory-description-modal-save']").Click();

        Assert.Equal("Updated description", savedText);
    }

    [Fact]
    public void ClickingCancel_FiresOnClose()
    {
        bool closed = false;
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.Find("[data-testid='inventory-description-modal-cancel']").Click();

        Assert.True(closed);
    }

    // --- Dialog semantics (composition of UI/ModalDialog) ---------------------
    // The full ARIA APG contract (trap, focus move-in/restore, scroll lock,
    // document-level Escape) lives in ModalDialogTest; these pin the composition.

    [Fact]
    public void Shown_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Descripción", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true));

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(c => c.IsOpen, false));

        module.VerifyInvoke("deactivateDialog");
    }

    [Fact]
    public async Task Escape_FromDocumentListener_Closes()
    {
        bool closed = false;
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.True(closed);
    }

    [Fact]
    public void BackdropClick_Closes()
    {
        bool closed = false;
        var cut = Render<InventoryDescriptionModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.Find(".backdrop-blur-md").Click();

        Assert.True(closed);
    }
}
