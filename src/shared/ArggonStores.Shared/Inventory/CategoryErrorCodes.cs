namespace ArggonStores.Shared.Inventory;

/// <summary>
/// Stable error codes and ProblemDetails extension metadata key for the category
/// endpoints, shared between the API mapping layer and the Blazor client so the
/// manager can render actionable copy classified by structured signals instead of by
/// the server's message text (spec result-error-handling-092, spec api-client-error-handling-001).
/// </summary>
public static class CategoryErrorCodes
{
    /// <summary>ProblemDetails extension key carrying the machine-readable error code.</summary>
    public const string CodeKey = "code";

    /// <summary>
    /// A sibling category (same parent, root siblings included) already uses the
    /// requested name. Mapped to 409 Conflict.
    /// </summary>
    public const string DuplicateName = "duplicate-category-name";

    /// <summary>The name is empty or whitespace only. Mapped to 400 Bad Request.</summary>
    public const string NameRequired = "category-name-required";

    /// <summary>The requested parent category does not exist. Mapped to 400 Bad Request.</summary>
    public const string ParentNotFound = "category-parent-not-found";

    /// <summary>The category still has products, so it cannot be deleted. Mapped to 400 Bad Request.</summary>
    public const string HasProducts = "category-has-products";

    /// <summary>The category still has subcategories, so it cannot be deleted. Mapped to 400 Bad Request.</summary>
    public const string HasSubcategories = "category-has-subcategories";
}
