using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1036 / ADR-0008 S4 (expand): nullable <c>StoreId</c> on
    /// <c>PaymentTransactions</c>, commit-per-batch backfill from
    /// <c>EcommerceOrders</c> (PROCEDURE + <c>suppressTransaction</c>), fail-closed
    /// orphan/NULL/mismatch checks, Stores FK + order-store composite FK + NOT NULL
    /// CHECK all <c>NOT VALID</c>, and <c>CREATE INDEX CONCURRENTLY</c>. Validation /
    /// <c>SET NOT NULL</c> land in <c>ValidatePaymentTransactionStoreId1036</c>.
    /// lock_timeout 5s on DDL; 0 before CONCURRENTLY. Reversible Down.
    /// </summary>
    public partial class AddPaymentTransactionStoreId1036 : Migration
    {
        private const string StoreIdIndex = "IX_PaymentTransactions_StoreId";
        private const string StoreOrderIndex = "IX_PaymentTransactions_StoreId_EcommerceOrderId";
        private const string StoresFk = "FK_PaymentTransactions_Stores_StoreId";
        private const string OrderStoreFk = "FK_PaymentTransactions_EcommerceOrders_Id_StoreId";
        private const string OrdersIdStoreUnique = "UQ_EcommerceOrders_Id_StoreId";
        private const string StoreIdNotNullCheck = "CK_PaymentTransactions_StoreId_NotNull";
        private const int BackfillBatchSize = 5000;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Expand: nullable first — never stamp Guid.Empty.
            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" ADD COLUMN IF NOT EXISTS "StoreId" uuid NULL;""");

            // M1: commit-per-batch backfill outside the migration transaction (PG PROCEDURE).
            migrationBuilder.Sql(
                $$"""
                CREATE OR REPLACE PROCEDURE public.backfill_payment_transaction_storeid_1036()
                LANGUAGE plpgsql
                AS $proc$
                DECLARE
                    updated integer;
                BEGIN
                    LOOP
                        UPDATE "PaymentTransactions" pt
                        SET "StoreId" = o."StoreId"
                        FROM "EcommerceOrders" o
                        WHERE pt."EcommerceOrderId" = o."Id"
                          AND pt."StoreId" IS NULL
                          AND pt.ctid = ANY (
                              ARRAY(
                                  SELECT pt2.ctid
                                  FROM "PaymentTransactions" pt2
                                  WHERE pt2."StoreId" IS NULL
                                  LIMIT {{BackfillBatchSize}}
                              )
                          );
                        GET DIAGNOSTICS updated = ROW_COUNT;
                        COMMIT;
                        EXIT WHEN updated = 0;
                    END LOOP;
                END;
                $proc$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                "CALL public.backfill_payment_transaction_storeid_1036();",
                suppressTransaction: true);

            migrationBuilder.Sql(
                "DROP PROCEDURE IF EXISTS public.backfill_payment_transaction_storeid_1036();",
                suppressTransaction: true);

            // Fail closed before constraining DDL (own transaction).
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    orphan_n bigint;
                    null_n bigint;
                    mismatch_n bigint;
                    sample text;
                BEGIN
                    SELECT count(*) INTO orphan_n
                    FROM "PaymentTransactions" pt
                    WHERE NOT EXISTS (
                        SELECT 1 FROM "EcommerceOrders" o WHERE o."Id" = pt."EcommerceOrderId"
                    );

                    IF orphan_n > 0 THEN
                        SELECT string_agg("Id"::text, ', ' ORDER BY "Id")
                        INTO sample
                        FROM (
                            SELECT pt."Id"
                            FROM "PaymentTransactions" pt
                            WHERE NOT EXISTS (
                                SELECT 1 FROM "EcommerceOrders" o WHERE o."Id" = pt."EcommerceOrderId"
                            )
                            ORDER BY pt."Id"
                            LIMIT 20
                        ) s;
                        RAISE EXCEPTION
                            '#1036 S4: % PaymentTransactions row(s) have no parent EcommerceOrder (cannot backfill StoreId). Samples: %',
                            orphan_n, sample;
                    END IF;

                    SELECT count(*) INTO null_n
                    FROM "PaymentTransactions"
                    WHERE "StoreId" IS NULL;

                    IF null_n > 0 THEN
                        RAISE EXCEPTION
                            '#1036 S4: % PaymentTransactions row(s) still have NULL StoreId after backfill',
                            null_n;
                    END IF;

                    SELECT count(*) INTO mismatch_n
                    FROM "PaymentTransactions" pt
                    JOIN "EcommerceOrders" o ON o."Id" = pt."EcommerceOrderId"
                    WHERE pt."StoreId" IS DISTINCT FROM o."StoreId";

                    IF mismatch_n > 0 THEN
                        SELECT string_agg(format('%s (pt=%s order=%s)', id, pt_store, order_store), '; ')
                        INTO sample
                        FROM (
                            SELECT pt."Id" AS id,
                                   pt."StoreId" AS pt_store,
                                   o."StoreId" AS order_store
                            FROM "PaymentTransactions" pt
                            JOIN "EcommerceOrders" o ON o."Id" = pt."EcommerceOrderId"
                            WHERE pt."StoreId" IS DISTINCT FROM o."StoreId"
                            ORDER BY pt."Id"
                            LIMIT 20
                        ) s;
                        RAISE EXCEPTION
                            '#1036 S4: % PaymentTransactions row(s) StoreId mismatch parent order. Samples: %',
                            mismatch_n, sample;
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            // L1 parent unique for composite FK (Id is already PK; (Id, StoreId) is free).
            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                $"""
                CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "{OrdersIdStoreUnique}"
                  ON "EcommerceOrders" ("Id", "StoreId");
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = '{OrdersIdStoreUnique}' AND i.indisvalid AND i.indisunique
                    ) THEN
                        RAISE EXCEPTION '#1036 index {OrdersIdStoreUnique} missing or INVALID after CREATE UNIQUE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            // M2 / #827: FKs + NOT NULL CHECK as NOT VALID (brief lock); VALIDATE in next migration.
            migrationBuilder.Sql(
                $"""
                ALTER TABLE "PaymentTransactions"
                  ADD CONSTRAINT "{StoresFk}"
                  FOREIGN KEY ("StoreId") REFERENCES "Stores" ("Id")
                  ON DELETE RESTRICT
                  NOT VALID;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                ALTER TABLE "PaymentTransactions"
                  ADD CONSTRAINT "{OrderStoreFk}"
                  FOREIGN KEY ("EcommerceOrderId", "StoreId")
                  REFERENCES "EcommerceOrders" ("Id", "StoreId")
                  ON DELETE CASCADE
                  NOT VALID;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                ALTER TABLE "PaymentTransactions"
                  ADD CONSTRAINT "{StoreIdNotNullCheck}"
                  CHECK ("StoreId" IS NOT NULL) NOT VALID;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                $"""CREATE INDEX CONCURRENTLY IF NOT EXISTS "{StoreIdIndex}" ON "PaymentTransactions" ("StoreId");""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""CREATE INDEX CONCURRENTLY IF NOT EXISTS "{StoreOrderIndex}" ON "PaymentTransactions" ("StoreId", "EcommerceOrderId");""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = '{StoreIdIndex}' AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#1036 index {StoreIdIndex} missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = '{StoreOrderIndex}' AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#1036 index {StoreOrderIndex} missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Constraints first — the composite FK depends on UQ_EcommerceOrders_Id_StoreId.
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                $"""ALTER TABLE "PaymentTransactions" DROP CONSTRAINT IF EXISTS "{StoreIdNotNullCheck}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""ALTER TABLE "PaymentTransactions" DROP CONSTRAINT IF EXISTS "{OrderStoreFk}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""ALTER TABLE "PaymentTransactions" DROP CONSTRAINT IF EXISTS "{StoresFk}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" DROP COLUMN IF EXISTS "StoreId";""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{StoreIdIndex}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{StoreOrderIndex}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{OrdersIdStoreUnique}";""",
                suppressTransaction: true);
        }
    }
}
