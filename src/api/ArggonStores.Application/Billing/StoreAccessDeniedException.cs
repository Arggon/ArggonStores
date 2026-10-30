namespace ArggonStores.Application.Billing;

/// <summary>Raised when staff login/refresh is refused by subscription capabilities (#973 S2).</summary>
public sealed class StoreAccessDeniedException : Exception
{
    public StoreAccessDeniedException(string code, string message) : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
