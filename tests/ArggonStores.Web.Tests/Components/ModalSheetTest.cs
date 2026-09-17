namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// bUnit tests for the ModalSheet primitive. One markup tree renders a bottom
/// sheet on small screens and a centered dialog on md+ (decision recorded on
/// task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog); bUnit cannot
/// emulate a viewport, so both arms of each responsive class pair are asserted.
/// Dialog semantics follow the ARIA APG dialog pattern (task-issue-80):
/// role=dialog, aria-modal, aria-labelledby, Esc to close, focus trap and
/// background scroll lock delegated to js/modalDialog.js.
/// </summary>
public class ModalSheetTest : BunitContext
{
    private int _closeCount;

    public ModalSheetTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/modalDialog.js");
    }

    private IRenderedComponent<ArggonStores.Web.Components.UI.ModalSheet> RenderSheet(
        Action<ComponentParameterCollectionBuilder<ArggonStores.Web.Components.UI.ModalSheet>>? configure = null)
    {
        return Render<ArggonStores.Web.Components.UI.ModalSheet>(parameters =>
        {
            parameters
                .Add(p => p.Title, "Abrir Turno de Caja")
                .Add(p => p.OnClose, () => _closeCount++)
                .AddChildContent("<p>body</p>");
            configure?.Invoke(parameters);
        });
    }

    [Fact]
    public void Hidden_RendersNothing()
    {
        var cut = RenderSheet(p => p.Add(x => x.Show, false));

        Assert.Equal("", cut.Markup.Trim());
        // A hidden dialog must not touch the JS runtime (no trap, no scroll lock).
        JSInterop.VerifyNotInvoke("activateDialog");
    }

    [Fact]
    public async Task OnEscape_FromDocumentListener_InvokesOnClose()
    {
        // Regression (bug-storefront-crash-on-weight-entry-and-checkout): the
        // document-level Escape listener in modalDialog.js calls back into
        // OnEscape, so Esc closes the dialog even when focus rests on the body
        // (observed on ShiftReportModal, where only the Cerrar button worked).
        var cut = RenderSheet(p => p.Add(x => x.Show, true));

        await cut.Instance.OnEscape();

        Assert.Equal(1, _closeCount);
    }

    [Fact]
    public async Task OnEscape_WhenHidden_DoesNotInvokeOnClose()
    {
        var cut = RenderSheet(p => p.Add(x => x.Show, false));

        await cut.Instance.OnEscape();

        Assert.Equal(0, _closeCount);
    }

    [Fact]
    public void Shown_RendersDialogSemantics()
    {
        var cut = RenderSheet(p => p.Add(x => x.Show, true));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.Equal(labelledBy, cut.Find("h2").GetAttribute("id"));
        Assert.Contains("Abrir Turno de Caja", cut.Markup);
        Assert.Contains("body", cut.Markup);
    }

    [Fact]
    public void Shown_RendersSheetAndCenteredDialogResponsiveClasses()
    {
        var cut = RenderSheet(p => p.Add(x => x.Show, true));

        // Sheet arm (<md) and centered-dialog arm (md+) coexist in one tree.
        Assert.Contains("items-end", cut.Markup);
        Assert.Contains("md:items-center", cut.Markup);
        Assert.Contains("rounded-t-2xl md:rounded-2xl", cut.Markup);
        Assert.Contains("animate-sheet-in md:animate-modal-in", cut.Markup);
        Assert.Contains("md:max-w-lg", cut.Markup);
    }

    [Fact]
    public void Shown_SupportsCustomDesktopWidth()
    {
        var cut = RenderSheet(p =>
        {
            p.Add(x => x.Show, true);
            p.Add(x => x.DesktopMaxWidthClass, "md:max-w-2xl");
        });

        Assert.Contains("md:max-w-2xl", cut.Markup);
        Assert.DoesNotContain("md:max-w-lg", cut.Markup);
    }

    [Fact]
    public void Escape_InvokesOnClose()
    {
        var cut = RenderSheet(p => p.Add(x => x.Show, true));

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.Equal(1, _closeCount);
    }

    [Fact]
    public void BackdropClick_InvokesOnClose()
    {
        var cut = RenderSheet(p => p.Add(x => x.Show, true));

        cut.Find("[data-testid='modal-sheet-backdrop']").Click();

        Assert.Equal(1, _closeCount);
    }

    [Fact]
    public void CloseButton_InvokesOnClose()
    {
        var cut = RenderSheet(p => p.Add(x => x.Show, true));

        cut.Find("[data-testid='modal-sheet-close']").Click();

        Assert.Equal(1, _closeCount);
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = RenderSheet(p => p.Add(x => x.Show, true));

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(x => x.Show, false));

        module.VerifyInvoke("deactivateDialog");
    }
}
