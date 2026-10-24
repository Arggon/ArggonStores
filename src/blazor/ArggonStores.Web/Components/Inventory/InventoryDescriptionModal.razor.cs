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
    private readonly PendingFocus focusDescInput = new();

    // Names the dialog: the visible heading is the title of this surface
    // (same convention as StorefrontWeightModal's titleId).
    private readonly string titleId = $"inventory-description-title-{Guid.NewGuid():N}";
    private readonly string counterId = $"inventory-description-counter-{Guid.NewGuid():N}";

    protected override void OnParametersSet()
    {
        if (IsOpen)
        {
            DescriptionDraft = Description ?? string.Empty;
            focusDescInput.Request();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await focusDescInput.RunAsync(() => JsRuntime.FocusAndSelectAsync(descModalInputRef));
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
