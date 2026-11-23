namespace ArggonStores.Web.Components.UI;

using ArggonStores.Web.Helpers;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;


public partial class QuantityStepper
{


























    [Parameter(CaptureUnmatchedValues = true)]
    public Dictionary<string, object>? AdditionalAttributes { get; set; }





















    [Parameter]
    public bool SelectOnFocus { get; set; }














    public ElementReference InputElement => _inputElement;

    [Inject]
    private IJSRuntime JsRuntime { get; set; } = default!;

    private ElementReference _inputElement;




    private async Task HandleFocus(FocusEventArgs e)
    {
        if (!SelectOnFocus)
        {
            return;
        }

        await JsRuntime.SelectTextAsync(_inputElement);
    }
}
