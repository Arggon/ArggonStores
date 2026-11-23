using AngleSharp.Dom;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Components;




public class PagerNavTests : BunitContext
{
    private readonly List<int> _requestedPages = [];

    public PagerNavTests()
    {


        Services.AddSingleton<ILogger<PagerNav>>(NullLogger<PagerNav>.Instance);
    }

    private IRenderedComponent<PagerNav> RenderPager(
        int currentPage,
        int totalPages,
        bool isBusy = false,
        string? cssClass = null,
        int? totalCount = null,
        int? pageSize = null,
        string? justify = null,
        Dictionary<string, object>? additionalAttributes = null)
    {
        return Render<PagerNav>(p =>
        {
            p.Add(x => x.CurrentPage, currentPage);
            p.Add(x => x.TotalPages, totalPages);
            p.Add(x => x.IsBusy, isBusy);
            p.Add(x => x.PageChanged, EventCallback.Factory.Create<int>(this, _requestedPages.Add));

            if (totalCount is not null)
            {
                p.Add(x => x.TotalCount, totalCount);
            }

            if (pageSize is not null)
            {
                p.Add(x => x.PageSize, pageSize);
            }

            if (justify is not null)
            {
                p.Add(x => x.Justify, justify);
            }

            if (cssClass is not null)
            {
                p.Add(x => x.Class, cssClass);
            }

            if (additionalAttributes is not null)
            {
                p.Add(x => x.AdditionalAttributes, additionalAttributes);
            }
        });
    }

    private (IElement anterior, IElement siguiente) PagerButtons(IRenderedComponent<PagerNav> cut)
    {
        var buttons = cut.FindAll("button").ToList();
        return (buttons[0], buttons[^1]);
    }



    [Fact]
    public void Render_WhenSinglePage_HidesNav()
    {
        var cut = RenderPager(currentPage: 1, totalPages: 1);

        Assert.Empty(cut.FindAll("nav"));
    }

    [Fact]
    public void Render_WhenZeroPages_HidesNav()
    {
        var cut = RenderPager(currentPage: 1, totalPages: 0);

        Assert.Empty(cut.FindAll("nav"));
    }

    [Fact]
    public void Render_WhenMultiplePages_ShowsLabeledNavWithCounter()
    {
        var cut = RenderPager(currentPage: 2, totalPages: 3);

        var nav = cut.Find("nav");
        Assert.Equal("paginación", nav.GetAttribute("aria-label"));
        Assert.Equal("false", nav.GetAttribute("aria-busy"));

        var counter = nav.QuerySelector("[aria-current='page']");
        Assert.NotNull(counter);
        Assert.Contains("Mostrando página 2 de 3", counter!.TextContent);
    }



    [Fact]
    public void AnteriorDisabled_OnFirstPage()
    {
        var cut = RenderPager(currentPage: 1, totalPages: 3);

        var (anterior, siguiente) = PagerButtons(cut);
        Assert.True(anterior.IsDisabled());
        Assert.False(siguiente.IsDisabled());
    }

    [Fact]
    public void SiguienteDisabled_OnLastPage()
    {
        var cut = RenderPager(currentPage: 3, totalPages: 3);

        var (anterior, siguiente) = PagerButtons(cut);
        Assert.False(anterior.IsDisabled());
        Assert.True(siguiente.IsDisabled());
    }

    [Fact]
    public void IsBusy_DisablesBothButtons_AndMarksNavBusy()
    {
        var cut = RenderPager(currentPage: 2, totalPages: 3, isBusy: true);

        Assert.Equal("true", cut.Find("nav").GetAttribute("aria-busy"));
        var (anterior, siguiente) = PagerButtons(cut);
        Assert.True(anterior.IsDisabled());
        Assert.True(siguiente.IsDisabled());
    }



    [Fact]
    public void NarrowViewportContract_ButtonsCarryAriaLabels_RowCanWrap_CounterStaysOneLine()
    {





        var cut = RenderPager(currentPage: 2, totalPages: 3);

        var (anterior, siguiente) = PagerButtons(cut);
        Assert.Equal("Anterior", anterior.GetAttribute("aria-label"));
        Assert.Equal("Siguiente", siguiente.GetAttribute("aria-label"));

        var labelSpans = cut.FindAll("nav button span.hidden");
        Assert.Equal(2, labelSpans.Count());
        Assert.All(labelSpans, span => Assert.Contains("sm:inline", span.GetAttribute("class")));

        var navClass = cut.Find("nav").GetAttribute("class");
        Assert.NotNull(navClass);
        Assert.Contains("flex-wrap", navClass);
        Assert.Contains("max-sm:gap-x-2", navClass);

        var counterClass = cut.Find("nav [aria-current='page']").GetAttribute("class");
        Assert.Contains("whitespace-nowrap", counterClass);
    }



    [Fact]
    public void PageButtons_HaveCursorPointerWithDisabledVariantFallback()
    {



        var cut = RenderPager(currentPage: 1, totalPages: 3);

        foreach (var button in cut.FindAll("button"))
        {
            var classAttribute = button.GetAttribute("class");
            Assert.NotNull(classAttribute);
            Assert.Contains("cursor-pointer", classAttribute);
            Assert.Contains("disabled:cursor-not-allowed", classAttribute);
        }
    }



    [Fact]
    public void RangeCounter_ShownWhenTotalCountAndPageSizeSupplied()
    {
        var cut = RenderPager(currentPage: 2, totalPages: 3, totalCount: 45, pageSize: 20);

        var counter = cut.Find("nav").QuerySelector("[aria-current='page']");
        Assert.NotNull(counter);
        Assert.Contains("Mostrando 21 - 40 de 45", counter!.TextContent);
        Assert.DoesNotContain("Mostrando página", counter.TextContent);
    }

    [Fact]
    public void RangeCounter_ClampsLastRowToTotalCount_OnFinalPartialPage()
    {
        var cut = RenderPager(currentPage: 3, totalPages: 3, totalCount: 45, pageSize: 20);

        var counter = cut.Find("nav").QuerySelector("[aria-current='page']");
        Assert.NotNull(counter);
        Assert.Contains("Mostrando 41 - 45 de 45", counter!.TextContent);
    }

    [Fact]
    public void SimpleCounter_KeptWhenRangeParamsOmitted()
    {


        var cut = RenderPager(currentPage: 2, totalPages: 3);

        var counter = cut.Find("nav").QuerySelector("[aria-current='page']");
        Assert.NotNull(counter);
        Assert.Contains("Mostrando página 2 de 3", counter!.TextContent);
    }

    [Fact]
    public void ChevronIcons_AreAriaHidden_ButtonsKeepCleanAccessibleNames()
    {



        var cut = RenderPager(currentPage: 1, totalPages: 3);

        var (anterior, siguiente) = PagerButtons(cut);
        Assert.Equal("true", anterior.QuerySelector("span.material-symbols-outlined")!.GetAttribute("aria-hidden"));
        Assert.Equal("true", siguiente.QuerySelector("span.material-symbols-outlined")!.GetAttribute("aria-hidden"));
    }

    [Theory]
    [InlineData(null, "justify-center")]
    [InlineData("center", "justify-center")]
    [InlineData("between", "justify-between")]
    [InlineData("start", "justify-start")]
    [InlineData("end", "justify-end")]
    [InlineData("nonsense", "justify-center")]
    public void Justify_SelectsRowAlignment_UnknownFallsBackToCenter(string? justify, string expectedClass)
    {
        var cut = justify is null
            ? RenderPager(currentPage: 1, totalPages: 3)
            : RenderPager(currentPage: 1, totalPages: 3, justify: justify);

        var classAttribute = cut.Find("nav").GetAttribute("class");
        Assert.NotNull(classAttribute);
        Assert.Contains(expectedClass, classAttribute);
        Assert.DoesNotContain("!", classAttribute);
    }



    [Fact]
    public void SiguienteClick_RaisesPageChangedWithNextPage()
    {
        var cut = RenderPager(currentPage: 1, totalPages: 3);

        var (_, siguiente) = PagerButtons(cut);
        siguiente.Click();

        Assert.Equal(new[] { 2 }, _requestedPages);
    }

    [Fact]
    public void AnteriorClick_RaisesPageChangedWithPreviousPage()
    {
        var cut = RenderPager(currentPage: 2, totalPages: 3);

        var (anterior, _) = PagerButtons(cut);
        anterior.Click();

        Assert.Equal(new[] { 1 }, _requestedPages);
    }

    [Fact]
    public void DisabledClick_DoesNotRaisePageChanged()
    {




        var firstPage = RenderPager(currentPage: 1, totalPages: 3);
        var (anteriorOnFirst, _) = PagerButtons(firstPage);
        anteriorOnFirst.Click();

        var lastPage = RenderPager(currentPage: 3, totalPages: 3);
        var (_, siguienteOnLast) = PagerButtons(lastPage);
        siguienteOnLast.Click();

        Assert.Empty(_requestedPages);
    }

    [Fact]
    public void BusyDisabledClick_StillRaisesPageChanged_HostOwnsRequestGating()
    {




        var cut = RenderPager(currentPage: 2, totalPages: 3, isBusy: true);

        var (_, siguiente) = PagerButtons(cut);
        siguiente.Click();

        Assert.Equal(new[] { 3 }, _requestedPages);
    }



    [Fact]
    public void Class_AndSplat_MergeIntoNav()
    {
        var cut = RenderPager(
            currentPage: 1,
            totalPages: 3,
            cssClass: "mt-10",
            additionalAttributes: new Dictionary<string, object> { ["data-testid"] = "pager-x" });


        var nav = cut.Find("nav[data-testid='pager-x']");
        Assert.Equal("paginación", nav.GetAttribute("aria-label"));

        var classAttribute = nav.GetAttribute("class");
        Assert.NotNull(classAttribute);
        Assert.Contains("flex items-center justify-center gap-4", classAttribute);
        Assert.Contains("mt-10", classAttribute);


        Assert.Equal(1, classAttribute.Split(' ').Count(token => token == "mt-10"));
    }

    [Fact]
    public void Class_AndSplatClass_MergeBothSources()
    {



        var cut = RenderPager(
            currentPage: 1,
            totalPages: 3,
            cssClass: "mt-10",
            additionalAttributes: new Dictionary<string, object> { ["class"] = "pager-host" });

        var classAttribute = cut.Find("nav").GetAttribute("class");

        Assert.NotNull(classAttribute);
        Assert.Contains("flex items-center justify-center gap-4", classAttribute);
        Assert.Contains("mt-10", classAttribute);
        Assert.Contains("pager-host", classAttribute);
        Assert.Equal(1, classAttribute.Split(' ').Count(token => token == "mt-10"));
        Assert.Equal(1, classAttribute.Split(' ').Count(token => token == "pager-host"));
    }

#if DEBUG
    [Fact]
    public void Render_WithOnAttribute_ThrowsInDebug()
    {



        var exception = Assert.Throws<InvalidOperationException>(() => RenderPager(
            currentPage: 1,
            totalPages: 3,
            additionalAttributes: new Dictionary<string, object> { ["onclick"] = "evil()" }));

        Assert.Contains("onclick", exception.Message);
    }
#endif
}
