namespace ArggonStores.Web.Services;


public enum ToastType
{
    Info,
    Success,

    Error,

    Warning
}











public sealed record ToastMessage(string Message, ToastType Type, long Sequence);
