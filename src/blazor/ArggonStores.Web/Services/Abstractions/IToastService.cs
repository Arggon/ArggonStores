namespace ArggonStores.Web.Services.Abstractions;


















public interface IToastService
{

    ToastMessage? Current { get; }

    event Action? OnChange;




















    void Show(string message, ToastType type = ToastType.Info, int durationMs = 5000);

    void Dismiss();






    bool IsCurrent(ToastMessage toast);





    void PauseAutoDismiss() { }

    bool IsAutoDismissPaused => false;

    void ResumeAutoDismiss() { }
}
