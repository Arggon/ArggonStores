using ArggonStores.Shared.Products;
using ArggonStores.Web.Helpers;
using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Services;

namespace ArggonStores.Web.Components.Inventory;

public partial class InventoryDescriptionModal : ComponentBase
{
    [Inject] private InputSelectService InputSelect { get; set; } = default!;

    [Parameter] public bool IsOpen { get; set; }
    [Parameter] public string? Description { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }
    [Parameter] public EventCallback<string> OnDescriptionSaved { get; set; }

    private string DescriptionDraft = "";
    private ElementReference descModalInputRef;
    private readonly PendingFocus focusDescInput = new();

    private readonly string titleId = $"inventory-description-title-{Guid.NewGuid():N}";
    internal const int NearLimitThreshold = 50;

    private string LimitStatus =>
        DescriptionDraft.Length >= ProductValidator.DescriptionMaxLength
            ? $"Llegaste al límite de {ProductValidator.DescriptionMaxLength} caracteres."
            : ProductValidator.DescriptionMaxLength - DescriptionDraft.Length <= NearLimitThreshold
                ? $"Te quedan menos de {NearLimitThreshold + 1} caracteres."
                : string.Empty;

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
        await focusDescInput.RunAsync(() => InputSelect.FocusAndSelectAsync(descModalInputRef));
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
