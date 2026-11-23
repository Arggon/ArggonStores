namespace ArggonStores.Web.Services.Abstractions;





public interface IShiftActionService
{
    event Action? OpenShiftRequested;
    event Action? PayInRequested;
    event Action? PayOutRequested;
    event Action? CloseShiftRequested;
    event Action? ShiftChanged;

    void RequestOpenShift();
    void RequestPayIn();
    void RequestPayOut();
    void RequestCloseShift();
    void NotifyShiftChanged();
}
