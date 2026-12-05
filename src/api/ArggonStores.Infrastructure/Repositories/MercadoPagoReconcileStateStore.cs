using ArggonStores.Application.Orders;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class MercadoPagoReconcileStateStore(PosDbContext db) : IMercadoPagoReconcileStateStore
{
    public async Task RecordOkAsync(DateTime finishedAtUtc, bool madeNoProgress, CancellationToken cancellationToken)
    {
        var finishedAt = DateTime.SpecifyKind(finishedAtUtc, DateTimeKind.Utc);
        var driftSweeps = madeNoProgress ? 1 : 0;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "MercadoPagoReconcileStates" ("Id", "LastOkAtUtc", "LastErrorAtUtc", "DriftSweeps")
            VALUES (1, {finishedAt}, NULL, {driftSweeps})
            ON CONFLICT ("Id") DO UPDATE
            SET "LastOkAtUtc" = EXCLUDED."LastOkAtUtc",
                "DriftSweeps" = CASE WHEN EXCLUDED."DriftSweeps" = 1 THEN "MercadoPagoReconcileStates"."DriftSweeps" + 1 ELSE 0 END
            """,
            cancellationToken);
    }

    public async Task RecordErrorAsync(DateTime finishedAtUtc, CancellationToken cancellationToken)
    {
        var finishedAt = DateTime.SpecifyKind(finishedAtUtc, DateTimeKind.Utc);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "MercadoPagoReconcileStates" ("Id", "LastErrorAtUtc")
            VALUES (1, {finishedAt})
            ON CONFLICT ("Id") DO UPDATE
            SET "LastErrorAtUtc" = EXCLUDED."LastErrorAtUtc"
            """,
            cancellationToken);
    }

    public async Task<MercadoPagoReconcileState> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Database
            .SqlQuery<StateRow>(
                $"""
                SELECT s."LastOkAtUtc",
                       s."LastErrorAtUtc",
                       s."DriftSweeps"
                FROM "MercadoPagoReconcileStates" s
                WHERE s."Id" = 1
                """)
            .ToListAsync(cancellationToken);

        return rows.Count == 0
            ? new MercadoPagoReconcileState(null, null, 0)
            : new MercadoPagoReconcileState(rows[0].LastOkAtUtc, rows[0].LastErrorAtUtc, rows[0].DriftSweeps);
    }

    public async Task<DateTime?> LastDoubleChargeRaisedAtAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Database
            .SqlQuery<RaisedAtRow>(
                $"""
                SELECT max(h."CreatedAt") AS "RaisedAt"
                FROM "OrderAttentionHistory" h
                WHERE h."Event" = {(int)OrderAttentionEvent.Raised}
                  AND h."Reason" = {(int)OrderAttentionReason.DoubleCharge}
                """)
            .ToListAsync(cancellationToken);

        return rows.Single().RaisedAt;
    }

    private sealed class StateRow
    {
        public DateTime? LastOkAtUtc { get; set; }

        public DateTime? LastErrorAtUtc { get; set; }

        public int DriftSweeps { get; set; }
    }

    private sealed class RaisedAtRow
    {
        public DateTime? RaisedAt { get; set; }
    }
}
