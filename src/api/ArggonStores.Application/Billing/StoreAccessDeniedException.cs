namespace ArggonStores.Application.Billing;


public sealed class StoreAccessDeniedException : Exception
{
    public StoreAccessDeniedException(string code, string message) : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
