using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Helpers;






public static class InputSelectInterop
{
    private const string ModulePath = "./js/inputSelect.js";






    public static async Task SelectTextAsync(this IJSRuntime jsRuntime, ElementReference element)
    {
        var module = await jsRuntime.InvokeAsync<IJSObjectReference>("import", ModulePath);
        await module.InvokeVoidAsync("selectText", element);
    }





    public static async Task FocusAndSelectAsync(this IJSRuntime jsRuntime, ElementReference element)
    {
        await element.FocusAsync();
        await jsRuntime.SelectTextAsync(element);
    }
}
