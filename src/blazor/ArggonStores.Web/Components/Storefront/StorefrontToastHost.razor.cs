using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Components.Storefront;









public partial class StorefrontToastHost : IDisposable
{
    [Inject]
    private IToastService ToastService { get; set; } = default!;



    private long toastSequence;

    protected override void OnInitialized()
    {
        ToastService.OnChange += HandleToastChanged;
    }

    private void HandleToastChanged()
    {
        if (ToastService.Current is { } toast)
        {
            toastSequence = toast.Sequence;
        }




        _ = InvokeAsync(StateHasChanged);
    }

    private void HandleToastClose()
    {


        if (ToastService.Current is { } toast && ToastService.IsCurrent(toast))
        {
            ToastService.Dismiss();
        }
    }



    private void HandlePausedChanged(bool paused)
    {
        if (paused)
        {
            ToastService.PauseAutoDismiss();
        }
        else
        {
            ToastService.ResumeAutoDismiss();
        }
    }

    public void Dispose()
    {
        ToastService.OnChange -= HandleToastChanged;
    }
}
