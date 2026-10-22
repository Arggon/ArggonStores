namespace ArggonStores.Web.Tests.Components.UI;

/// <summary>
/// bUnit tests for the ModalDialog primitive — the dialog-semantics half of the
/// ModalSheet pattern (ARIA APG): role=dialog, aria-modal, an accessible name,
/// Esc to close, focus trap, focus move-in/restore and background scroll lock,
/// all delegated to js/modalDialog.js. Custom-presentation dialogs (POS item
/// modals, POS payment, product form) compose this primitive; ModalSheet renders
/// its sheet/centered presentation on top of it.
/// </summary>
public class ModalDialogTest : BunitContext
{
    private int _closeCount;

    public ModalDialogTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/modalDialog.js");
    }

    private IRenderedComponent<ModalDialog> RenderDialog(
        Action<ComponentParameterCollectionBuilder<ModalDialog>>? configure = null)
    {
        return Render<ModalDialog>(parameters =>
        {
            parameters
                .Add(p => p.LabelledBy, "modal-dialog-title")
                .Add(p => p.OnClose, () => _closeCount++)
                .AddChildContent("<h2 id=\"modal-dialog-title\">Editar producto</h2><input id=\"field\" />");
            configure?.Invoke(parameters);
        });
    }

    [Fact]
    public void Open_RendersDialogSemantics()
    {
        var cut = RenderDialog();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.Equal("-1", dialog.GetAttribute("tabindex"));
        Assert.Equal("modal-dialog-title", dialog.GetAttribute("aria-labelledby"));
        Assert.Null(dialog.GetAttribute("aria-label"));
        Assert.Equal("modal-dialog-title", cut.Find("h2").GetAttribute("id"));
        Assert.Contains("Editar producto", cut.Markup);
    }

    [Fact]
    public void Closed_RendersNothing()
    {
        var cut = RenderDialog(p => p.Add(x => x.Open, false));

        Assert.Equal("", cut.Markup.Trim());
    }

    [Fact]
    public void WithoutLabelledBy_UsesAriaLabel()
    {
        var cut = Render<ModalDialog>(p => p
            .Add(x => x.Label, "Pago en efectivo")
            .AddChildContent("<p>body</p>"));

        var dialog = cut.Find("[role='dialog']");
        Assert.Null(dialog.GetAttribute("aria-labelledby"));
        Assert.Equal("Pago en efectivo", dialog.GetAttribute("aria-label"));
    }

    [Fact]
    public void WithoutAccessibleName_Throws()
    {
        // A nameless dialog is a defect, not a style choice: the primitive fails
        // fast so a new dialog cannot silently drop the ARIA contract.
        var exception = Assert.Throws<InvalidOperationException>(() =>
            Render<ModalDialog>(p => p.AddChildContent("<p>body</p>")));

        Assert.Contains("accessible name", exception.Message);
    }

    [Fact]
    public void Escape_InvokesOnClose()
    {
        var cut = RenderDialog();

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.Equal(1, _closeCount);
    }

    [Fact]
    public async Task OnEscape_FromDocumentListener_InvokesOnClose()
    {
        // Regression (bug-storefront-crash-on-weight-entry-and-checkout): the
        // document-level Escape listener in modalDialog.js calls back into
        // OnEscape, so Esc closes the dialog even when focus rests on the body.
        var cut = RenderDialog();

        await cut.Instance.OnEscape();

        Assert.Equal(1, _closeCount);
    }

    [Fact]
    public async Task OnEscape_WhenClosed_DoesNotInvokeOnClose()
    {
        var cut = RenderDialog(p => p.Add(x => x.Open, false));

        await cut.Instance.OnEscape();

        Assert.Equal(0, _closeCount);
    }

    [Fact]
    public void Open_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = RenderDialog();

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(x => x.Open, false));

        module.VerifyInvoke("deactivateDialog");
    }

    [Fact]
    public void Open_DoesNotReactivateOnRerender()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = RenderDialog();
        cut.Render(p => p.Add(x => x.Label, null));

        Assert.Single(module.Invocations["activateDialog"]);
    }
}
