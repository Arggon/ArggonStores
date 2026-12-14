namespace ArggonStores.Web.Tests.Components.UI;

public class QueryStateViewTest : BunitContext
{
    private static QueryResult<string> Empty => new(null, isLoading: false, isError: false, error: null);

    [Fact]
    public void Loading_WithoutTemplate_DrawsSpinner()
    {
        var cut = Render<QueryStateView<string>>(p => p.Add(c => c.Result, QueryResult<string>.Loading()));

        Assert.Single(cut.FindAll("svg.animate-spin"));
    }

    [Fact]
    public void Loading_WithTemplate_DrawsTemplateInsteadOfSpinner()
    {
        var cut = Render<QueryStateView<string>>(p => p
            .Add(c => c.Result, QueryResult<string>.Loading())
            .Add(c => c.LoadingTemplate, (RenderFragment)(b => b.AddContent(0, "Cargando el reporte"))));

        Assert.Contains("Cargando el reporte", cut.Markup);
        Assert.Empty(cut.FindAll("svg.animate-spin"));
    }

    [Fact]
    public void Error_WithoutTemplate_DrawsErrorStateWithMessage()
    {
        var cut = Render<QueryStateView<string>>(p => p.Add(c => c.Result, QueryResult<string>.FromError("Probá de nuevo en unos segundos.")));

        Assert.Contains("Probá de nuevo en unos segundos.", cut.Markup);
        Assert.Equal("error", cut.Find(".material-symbols-outlined").TextContent.Trim());
        Assert.Empty(cut.FindAll("svg.animate-spin"));
    }

    [Fact]
    public void Error_WithTemplate_DrawsTemplateWithMessage()
    {
        var cut = Render<QueryStateView<string>>(p => p
            .Add(c => c.Result, QueryResult<string>.FromError("Revisá el rango de fechas."))
            .Add(c => c.ErrorTemplate, (RenderFragment<string?>)(message => b => b.AddContent(0, $"fallo: {message}"))));

        Assert.Contains("fallo: Revisá el rango de fechas.", cut.Markup);
        Assert.DoesNotContain("Error de carga", cut.Markup);
        Assert.Empty(cut.FindAll("svg.animate-spin"));
    }

    [Fact]
    public void Empty_WithTemplate_DrawsTemplate()
    {
        var cut = Render<QueryStateView<string>>(p => p
            .Add(c => c.Result, Empty)
            .Add(c => c.EmptyTemplate, (RenderFragment)(b => b.AddContent(0, "Sin datos"))));

        Assert.Contains("Sin datos", cut.Markup);
        Assert.Empty(cut.FindAll("svg.animate-spin"));
    }

    [Fact]
    public void Empty_WithoutTemplate_DrawsNothing()
    {
        var cut = Render<QueryStateView<string>>(p => p.Add(c => c.Result, Empty));

        Assert.Empty(cut.FindAll("*"));
    }

    [Fact]
    public void Data_DrawsChildContentWithItem()
    {
        var cut = Render<QueryStateView<string>>(p => p
            .Add(c => c.Result, QueryResult<string>.FromCache("42 ventas"))
            .Add(c => c.ChildContent, (RenderFragment<string>)(item => b => b.AddContent(0, $"reporte: {item}"))));

        Assert.Contains("reporte: 42 ventas", cut.Markup);
        Assert.Empty(cut.FindAll("svg.animate-spin"));
    }

    [Fact]
    public void ErrorAfterLoading_ReplacesSpinnerWithError()
    {
        var cut = Render<QueryStateView<string>>(p => p.Add(c => c.Result, QueryResult<string>.Loading()));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("svg.animate-spin")));

        cut.Render(p => p.Add(c => c.Result, QueryResult<string>.FromError("Probá de nuevo en unos segundos.")));

        Assert.Contains("Probá de nuevo en unos segundos.", cut.Markup);
        Assert.Empty(cut.FindAll("svg.animate-spin"));
    }
}
