using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Common;

public static class ReconcileSeed
{
    public static async Task AddEnabledStoreAsync(PosDbContext context, Guid storeId)
    {
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(
            storeId, "Mercado Pago Store", "1 Flag St", null, null, null, null, null, null, $"reconcile-{storeId:N}", now));
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: "encrypted-token",
            publicKey: "APP_USR-public-key",
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null);
        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }

    public static async Task AddAttentionAsync(
        PosDbContext context,
        OrderAttentionEvent evt,
        OrderAttentionReason reason,
        DateTime atUtc)
    {
        var storeId = Guid.NewGuid();
        await LegacyStoreSql.InsertAsync(context, storeId, "Attention Store", "1 Flag St", $"attention-{storeId:N}", atUtc);
        var order = new EcommerceOrder(
            Guid.NewGuid(),
            storeId,
            Guid.NewGuid(),
            Guid.NewGuid().ToString("N"),
            "Attention Customer",
            "attention@test.com",
            null,
            FulfillmentMethod.Pickup,
            null,
            null,
            null,
            null,
            null,
            null,
            50m,
            5m,
            55m,
            atUtc,
            EcommerceOrderStatus.PendingPayment,
            PaymentStatus.Pending,
            null,
            atUtc)
        {
            Items = [new EcommerceOrderItem(Guid.NewGuid(), Guid.NewGuid(), "Attention Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)],
        };
        context.EcommerceOrders.Add(order);
        context.OrderAttentionHistory.Add(evt == OrderAttentionEvent.Raised
            ? OrderAttentionHistory.Raised(order, reason, null, atUtc)
            : OrderAttentionHistory.Resolved(order, reason, Guid.NewGuid(), atUtc));
        await context.SaveChangesAsync();
    }
}
