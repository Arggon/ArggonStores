using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Privacy;
using ArggonStores.Web.Models;

namespace ArggonStores.Web.Helpers;

public static class DataTransferConsentRejection
{
    public static bool Is(ApiException exception) =>
        exception.StatusCode == 400
        && exception.TryGetProblemDetails(out var problem)
        && problem?.Extensions is { } extensions
        && extensions.TryGetValue(CartErrorCodes.CodeKey, out var code)
        && code.ValueKind == JsonValueKind.String
        && DataTransferConsentErrorCodes.IsDataTransferConsent(code.GetString());
}
