namespace ArggonStores.Domain.Enums;





public enum SubscriptionStatus
{
    Trial = 0,
    Active = 1,
    AwaitingPaymentMethod = 2,
    PastDue = 3,
    ReadOnly = 4,
    Suspended = 5,
    Cancelled = 6
}
