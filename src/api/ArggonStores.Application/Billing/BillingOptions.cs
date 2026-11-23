using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Application.Billing;












public sealed class BillingOptions
{
    public const string SectionName = "Billing";


    public bool SubscriptionsEnabled { get; set; }







    public bool SelfServiceCancelEnabled { get; set; }







    public bool ConstanciaEmailDeliveryEnabled { get; set; }












    public bool AcuseEmailDeliveryEnabled { get; set; }
















    public bool ConstanciaViewEnabled { get; set; }










    public bool ArrepentimientoAutoRefundEnabled { get; set; }





    public int ArrepentimientoRefundDeadlineHours { get; set; } = 72;





    public int ArrepentimientoRefundMaxFailures { get; set; } = 12;









    public int ArrepentimientoRefundInFlightUnknownHours { get; set; } = 168;






    public bool ArrepentimientoLiveRefundsEnabled { get; set; }





    public string? PublicAppBaseUrl { get; set; }


    public int GraceDays { get; set; } = 7;


    public int SuspendDays { get; set; } = 14;





    public int RetentionDaysAfterSuspend { get; set; } = 90;





    public int PastDueGraceDays { get; set; } = 10;


    public int PastDueReadOnlyFromDay { get; set; } = 15;


    public int PastDueSuspendFromDay { get; set; } = 30;






    public int PastDueRetentionDays { get; set; } = 90;





    public int[] TrialReminderDaysBeforeEnd { get; set; } = [14, 7, 1];





    public int GapJobBatchSize { get; set; } = 500;





    public int BandUpgradeNoticeDays { get; set; } = 15;





    public int BandDowngradeCycles { get; set; } = 2;




    public int GmvWindowDays { get; set; } = 90;




    public int BandJobBatchSize { get; set; } = 500;





    public int BandAmountReconcileMaxAttempts { get; set; } = 2;








    public bool PlatformInvoicingEnabled { get; set; }






    public PlatformFiscalEnvironment PlatformInvoicingEnvironment { get; set; } =
        PlatformFiscalEnvironment.Homologacion;




    public int PlatformInvoicingBatchSize { get; set; } = 25;





    public int PlatformInvoicingLeaseSeconds { get; set; } = 300;






    public int PlatformInvoicingGatewayTimeoutSeconds { get; set; } = 30;






    public string? PlatformInvoicingQrBaseUrl { get; set; }






    public int PlatformInvoicingIssueSlaHours { get; set; } = 24;









    public bool PlatformInvoiceOpsEnabled { get; set; }






    public bool MonotributoTripwireEnabled { get; set; }





    public decimal MonotributoCapArs { get; set; } = MonotributoDefaults.RecategorizationCapArs;


    public string MonotributoCapLabel { get; set; } = MonotributoDefaults.RecategorizationCapLabel;





    public decimal MonotributoExitCapArs { get; set; } = MonotributoDefaults.RegimeExitCapArs;


    public string MonotributoExitCapLabel { get; set; } = MonotributoDefaults.RegimeExitCapLabel;


    public decimal MonotributoWatchRatio { get; set; } = MonotributoDefaults.WatchRatio;


    public decimal MonotributoUrgentRatio { get; set; } = MonotributoDefaults.UrgentRatio;





    public bool MonotributoTripwireProjectionEnabled { get; set; } = true;





    public decimal MonotributoUnitPriceMaxArs { get; set; } = 716_840.77m;





    public bool MonotributoUnitPriceCheckEnabled { get; set; }










    public string MonotributoIssuerCuit { get; set; } = string.Empty;
}
