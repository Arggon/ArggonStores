namespace ArggonStores.Api.Filters;





[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class StoreAccessAllowAttribute : Attribute
{
    public StoreAccessAllowAttribute(StoreAccessAllowKind kind) => Kind = kind;

    public StoreAccessAllowKind Kind { get; }
}
