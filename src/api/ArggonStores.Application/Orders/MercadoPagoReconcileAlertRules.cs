namespace ArggonStores.Application.Orders;

public static class MercadoPagoReconcileAlertRules
{
    public static bool MadeNoProgress(int candidates, int reconciled, int failed) =>
        candidates > 0 && reconciled == 0 && failed > 0;
}
