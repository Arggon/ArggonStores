namespace ArggonStores.Application.Orders;






public sealed class ReconcileOptions
{
    public const string SectionName = "Reconcile";


    public bool Enabled { get; set; }


    public bool DryRun { get; set; }


    public int PendingMinAgeMinutes { get; set; } = 30;


    public int MaxPendingAgeDays { get; set; } = 14;


    public int PeriodMinutes { get; set; } = 15;


    public int PageSize { get; set; } = 50;





    public int PerStoreHttpBudget { get; set; } = 20;


    public int InitialDelaySeconds { get; set; } = 60;
}
