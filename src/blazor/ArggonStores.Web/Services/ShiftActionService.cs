namespace ArggonStores.Web.Services;

using ArggonStores.Web.Services.Abstractions;

public sealed class ShiftActionService : IShiftActionService
{
    public event Action? OpenShiftRequested;
    public event Action? PayInRequested;
    public event Action? PayOutRequested;
    public event Action? CloseShiftRequested;
    public event Action? ShiftChanged;

    public void RequestOpenShift() => OpenShiftRequested?.Invoke();
    public void RequestPayIn() => PayInRequested?.Invoke();
    public void RequestPayOut() => PayOutRequested?.Invoke();
    public void RequestCloseShift() => CloseShiftRequested?.Invoke();
    public void NotifyShiftChanged() => ShiftChanged?.Invoke();
}
