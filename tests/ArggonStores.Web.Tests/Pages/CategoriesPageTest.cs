using System.Net;
using System.Text.Json;
using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// bUnit tests for the manager's category screen (spec category-manager-NNN). The API
/// owns the rules; this suite pins the other half of the contract: a refused write
/// renders an actionable sentence in the UI's language (never a raw body, a reason
/// phrase or a .NET message), the form stays submittable, and a list that could not be
/// read says so instead of claiming the store has no categories.
/// </summary>
public class CategoriesPageTest : BunitContext
{
    private static readonly Guid DairyId = Guid.Parse("c0000000-0000-4000-8000-000000000001");
    private static readonly Guid BakeryId = Guid.Parse("c0000000-0000-4000-8000-000000000002");

    private readonly Mock<ICategoryService> _categoryService = new();
    private readonly Mock<IAuthState> _authState = new();

    public CategoriesPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);

        _authState.SetupGet(a => a.StoreId).Returns("store-1");
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_categoryService.Object);
        Services.AddSingleton<ILogger<Categories>>(NullLogger<Categories>.Instance);
    }

    private static List<CategoryListDto> SeedCategories() =>
    [
        new() { Id = DairyId, Name = "Lácteos", ProductCount = 3 },
        new() { Id = BakeryId, Name = "Panadería", ProductCount = 0 },
    ];

    private void SetupList(List<CategoryListDto>? categories = null, string? error = null, int? statusCode = null)
    {
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<CategoryListDto>>(
                error is null ? categories ?? SeedCategories() : null,
                isLoading: false,
                isError: error is not null,
                error: error,
                isStale: false,
                statusCode: statusCode));
    }

    /// <summary>Builds the ApiException the ApiClient would throw for a coded ProblemDetails body.</summary>
    private static ApiException CodedFailure(HttpStatusCode status, string code, string detail) =>
        new((int)status,
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["type"] = "about:blank",
                ["title"] = "Bad Request",
                ["status"] = (int)status,
                ["detail"] = detail,
                ["code"] = code
            }),
            status.ToString());

    // The name field binds on oninput, so the typed value arrives through Input().
    private void FillName(IRenderedComponent<Categories> cut, string name)
    {
        cut.Find("[data-testid='categories-name']").Input(name);
        cut.Find("[data-testid='categories-save']").Click();
    }

    private static string FormError(IRenderedComponent<Categories> cut) =>
        cut.Find("[data-testid='categories-form-error']").TextContent.Trim();

    // The banner carries an icon span next to the sentence, so the copy assertions read
    // the message element itself.
    private static string ActionError(IRenderedComponent<Categories> cut) =>
        cut.Find("[data-testid='categories-error-text']").TextContent.Trim();

    [Fact]
    public void LoadsCatalog_RendersEveryCategory()
    {
        SetupList();

        var cut = Render<Categories>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{BakeryId}']")));
    }

    [Fact]
    public void DuplicateNameRejection_ShowsActionableCopy_AndKeepsTheFormSubmittable()
    {
        SetupList();
        var created = 0;
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                created++;
                return created == 1
                    ? throw CodedFailure(HttpStatusCode.Conflict, CategoryErrorCodes.DuplicateName,
                        "A category named 'Lácteos' already exists under the same parent.")
                    : new CategoryListDto { Id = Guid.NewGuid(), Name = "Lácteos" };
            });

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));

        cut.Find("[data-testid='categories-create-open']").Click();
        FillName(cut, "Lácteos");

        // Rejected write: an actionable sentence, no server text, no JSON, and — because
        // the write never landed — no reload of the list either.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-form-error']")));
        Assert.Contains("Ya existe una categoría con ese nombre", FormError(cut));
        Assert.DoesNotContain("already exists", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"code\"", cut.Markup, StringComparison.Ordinal);
        _categoryService.Verify(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()), Times.Once);

        // Recovery: the form is still open with the typed value and the button live, so
        // the same submission can be retried once the name is corrected.
        var nameInput = cut.Find("[data-testid='categories-name']") as IElement;
        Assert.Equal("Lácteos", nameInput!.GetAttribute("value"));
        Assert.False(cut.Find("[data-testid='categories-save']").HasAttribute("disabled"));

        cut.Find("[data-testid='categories-name']").Input("Lácteos Frescos");
        cut.Find("[data-testid='categories-save']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='categories-form-error']")));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='categories-name']")));
        _categoryService.Verify(s => s.CreateCategoryAsync(
            It.Is<CreateCategoryRequest>(r => r.Name == "Lácteos Frescos"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void UncodedSaveRejection_ShowsGenericCopy_NotTheServerBody()
    {
        SetupList();
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(400,
                "{\"title\":\"Bad Request\",\"detail\":\"Npgsql.PostgresException: 23505 duplicate key\"}",
                "Bad Request"));

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));

        cut.Find("[data-testid='categories-create-open']").Click();
        FillName(cut, "Congelados");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-form-error']")));
        Assert.Equal("No se pudo guardar la categoría. Revisá los datos e intentá de nuevo.", FormError(cut));
        Assert.DoesNotContain("Npgsql", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Bad Request", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ConflictWithoutCode_StillReadsAsADuplicateName()
    {
        SetupList();
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(409, string.Empty, "Conflict"));

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));

        cut.Find("[data-testid='categories-create-open']").Click();
        FillName(cut, "Panadería");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-form-error']")));
        Assert.Contains("Ya existe una categoría con ese nombre", FormError(cut));
    }

    [Fact]
    public void MissingParentOnUpdate_ExplainsWhichFieldIsWrong()
    {
        SetupList();
        _categoryService
            .Setup(s => s.UpdateCategoryAsync(It.IsAny<Guid>(), It.IsAny<UpdateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(CodedFailure(HttpStatusCode.BadRequest, CategoryErrorCodes.ParentNotFound,
                "Parent category with id '...' was not found."));

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));

        cut.Find($"[data-testid='category-row-{DairyId}'] [data-testid='category-edit']").Click();
        cut.Find("[data-testid='categories-save']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-form-error']")));
        Assert.Contains("categoría padre", FormError(cut), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeleteBlockedByProducts_ExplainsHowToUnblock_AndKeepsTheRow()
    {
        SetupList();
        _categoryService
            .Setup(s => s.DeleteCategoryAsync(DairyId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(CodedFailure(HttpStatusCode.BadRequest, CategoryErrorCodes.HasProducts,
                "Cannot delete category that has products"));

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));

        cut.Find($"[data-testid='category-row-{DairyId}'] [data-testid='category-delete']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-error']")));
        Assert.Contains("productos asignados", ActionError(cut));
        Assert.DoesNotContain("Cannot delete category", cut.Markup, StringComparison.Ordinal);
        // The row survives the refused delete, so the manager never lies about the catalog.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));
    }

    [Fact]
    public void DeleteBlockedBySubcategories_ExplainsHowToUnblock()
    {
        SetupList();
        _categoryService
            .Setup(s => s.DeleteCategoryAsync(BakeryId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(CodedFailure(HttpStatusCode.BadRequest, CategoryErrorCodes.HasSubcategories,
                "Cannot delete category that has subcategories"));

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{BakeryId}']")));

        cut.Find($"[data-testid='category-row-{BakeryId}'] [data-testid='category-delete']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-error']")));
        Assert.Contains("subcategorías", ActionError(cut));
    }

    [Fact]
    public void UncodedDeleteFailure_ShowsGenericCopy_NotTheServerBody()
    {
        SetupList();
        _categoryService
            .Setup(s => s.DeleteCategoryAsync(DairyId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(500, "{\"error\":\"An error occurred\"}", "Internal Server Error"));

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));

        cut.Find($"[data-testid='category-row-{DairyId}'] [data-testid='category-delete']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-error']")));
        Assert.Equal("No se pudo eliminar la categoría. Intentá de nuevo.", ActionError(cut));
        Assert.DoesNotContain("An error occurred", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadFailure_ShowsARetryableError_NotTheEmptyState()
    {
        // The query cache returns failures as a QueryResult instead of rethrowing, so a
        // failed load used to render "Aún no hay categorías" as if the store were empty.
        SetupList(categories: null, error: "Bad Request", statusCode: 500);

        var cut = Render<Categories>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-load-error']")));
        Assert.NotEmpty(cut.FindAll("[data-testid='categories-retry']"));
        Assert.Empty(cut.FindAll("[data-testid='categories-create-empty']"));
        Assert.DoesNotContain("Aún no hay categorías", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadFailure_RetryReloadsTheList()
    {
        var attempt = 0;
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                attempt++;
                return attempt == 1
                    ? new QueryResult<List<CategoryListDto>>(null, isLoading: false, isError: true,
                        error: "Bad Request", isStale: false, statusCode: 500)
                    : new QueryResult<List<CategoryListDto>>(SeedCategories(), isLoading: false, isError: false,
                        error: null, isStale: false);
            });

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-load-error']")));

        cut.Find("[data-testid='categories-retry']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='categories-load-error']")));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));
    }

    [Fact]
    public void TransportFailureOnSave_ShowsGenericCopyAndKeepsTheForm()
    {
        SetupList();
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var cut = Render<Categories>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-row-{DairyId}']")));

        cut.Find("[data-testid='categories-create-open']").Click();
        FillName(cut, "Bebidas");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='categories-form-error']")));
        Assert.Equal("No se pudo guardar la categoría. Revisá los datos e intentá de nuevo.", FormError(cut));
        Assert.DoesNotContain("network down", cut.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("[data-testid='categories-name']"));
    }
}
