using ArggonStores.Web.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Components.Inventory;

public partial class InventoryDescriptionModal : ComponentBase
{
    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;

    [Parameter] public bool IsOpen { get; set; }
    [Parameter] public string? Description { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }
    [Parameter] public EventCallback<string> OnDescriptionSaved { get; set; }

    private string DescriptionDraft = "";
    private ElementReference descModalInputRef;
    private bool shouldFocusDescInput;

    protected override void OnParametersSet()
    {
        if (IsOpen)
        {
            DescriptionDraft = Description ?? string.Empty;
            shouldFocusDescInput = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (shouldFocusDescInput)
        {
            shouldFocusDescInput = false;
            await JsRuntime.FocusAndSelectAsync(descModalInputRef);
        }
    }

    private async Task HandleClose()
    {
        await OnClose.InvokeAsync();
    }

    private async Task HandleSave()
    {
        var value = string.IsNullOrWhiteSpace(DescriptionDraft) ? "" : DescriptionDraft.Trim();
        await OnDescriptionSaved.InvokeAsync(value);
    }
}
