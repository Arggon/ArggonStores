namespace ArggonStores.Domain.Enums;

/// <summary>Cancel reason string codes (varchar), not an EF enum.</summary>
public static class SubscriptionCancelReasons
{
    public const string Baja = "Baja";
    public const string Arrepentimiento = "Arrepentimiento";
    public const string MpAutoCancel = "MpAutoCancel";
    public const string Admin = "Admin";
    public const string RetentionElapsed = "RetentionElapsed";
}
