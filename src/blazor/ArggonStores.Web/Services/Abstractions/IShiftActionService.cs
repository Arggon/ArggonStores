namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Decoupled communication between the header shift badge (PosLayout)
/// and the Checkout page for shift-related actions.
/// </summary>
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
