namespace ArggonStores.Api.Filters;

/// <summary>
/// Tags a controller/action with the capability kind(s) the store access gate requires.
/// Multiple attributes on one action = OR.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class StoreAccessAllowAttribute : Attribute
{
    public StoreAccessAllowAttribute(StoreAccessAllowKind kind) => Kind = kind;

    public StoreAccessAllowKind Kind { get; }
}
