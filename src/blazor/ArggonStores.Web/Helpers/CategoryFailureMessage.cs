using System.Text.Json;
using ArggonStores.Shared.Inventory;
using ArggonStores.Web.Models;

namespace ArggonStores.Web.Helpers;

/// <summary>
/// User-facing copy for a failed category write, shared by every surface that manages
/// categories (the manager's category screen and the inventory "Gestionar categorías"
/// modal) so the two never drift into different wording for the same failure.
/// <para>
/// The API owns the rules and reports each refusal with a stable
/// <see cref="CategoryErrorCodes"/> identifier in the ProblemDetails <c>code</c>
/// extension; this maps that structured signal (falling back to the HTTP status for an
/// uncoded conflict) to a sentence that says what to do next, in the UI's language.
/// Classification never inspects the response text, so a raw body, an HTTP reason
/// phrase or a .NET message can never reach the user — an unknown code falls back to a
/// generic per-action sentence instead (spec category-manager-142).
/// </para>
/// </summary>
public static class CategoryFailureMessage
{
    private const int ConflictStatusCode = 409;

    public const string LoadFailed =
        "No se pudieron cargar las categorías. Revisá la conexión y volvé a intentarlo.";

    public const string SaveFailed =
        "No se pudo guardar la categoría. Revisá los datos e intentá de nuevo.";

    public const string DeleteFailed =
        "No se pudo eliminar la categoría. Intentá de nuevo.";

    private const string DuplicateName =
        "Ya existe una categoría con ese nombre en el mismo nivel. Usá un nombre diferente.";

    /// <summary>Copy for a refused create or update.</summary>
    public static string ForSave(Exception error) => ReadErrorCode(error) switch
    {
        CategoryErrorCodes.DuplicateName => DuplicateName,
        CategoryErrorCodes.NameRequired => "El nombre de la categoría es requerido",
        CategoryErrorCodes.ParentNotFound => "La categoría padre seleccionada ya no existe. Elegí otra o dejá \"Ninguna\".",
        _ when IsConflict(error) => DuplicateName,
        _ => SaveFailed,
    };

    /// <summary>
    /// Copy for a refused delete: the two rules that block one say how to unblock it
    /// (reassign/remove the products, or remove/move the subcategories).
    /// </summary>
    public static string ForDelete(Exception error) => ReadErrorCode(error) switch
    {
        CategoryErrorCodes.HasProducts =>
            "No se puede eliminar: la categoría tiene productos asignados. Reasignalos a otra categoría o eliminalos primero.",
        CategoryErrorCodes.HasSubcategories =>
            "No se puede eliminar: la categoría tiene subcategorías. Eliminá o mové las subcategorías primero.",
        _ => DeleteFailed,
    };

    private static bool IsConflict(Exception error) => error is ApiException { StatusCode: ConflictStatusCode };

    private static string? ReadErrorCode(Exception error) =>
        error is ApiException api && api.TryGetProblemDetails(out var problem) &&
        problem?.Extensions is { } extensions &&
        extensions.TryGetValue(CategoryErrorCodes.CodeKey, out var codeElement) &&
        codeElement.ValueKind == JsonValueKind.String
            ? codeElement.GetString()
            : null;
}
