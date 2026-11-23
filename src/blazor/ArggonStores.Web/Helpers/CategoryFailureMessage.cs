using System.Text.Json;
using ArggonStores.Shared.Inventory;
using ArggonStores.Web.Models;

namespace ArggonStores.Web.Helpers;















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


    public static string ForSave(Exception error) => ReadErrorCode(error) switch
    {
        CategoryErrorCodes.DuplicateName => DuplicateName,
        CategoryErrorCodes.NameRequired => "El nombre de la categoría es requerido",
        CategoryErrorCodes.ParentNotFound => "La categoría padre seleccionada ya no existe. Elegí otra o dejá \"Ninguna\".",
        _ when IsConflict(error) => DuplicateName,
        _ => SaveFailed,
    };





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
