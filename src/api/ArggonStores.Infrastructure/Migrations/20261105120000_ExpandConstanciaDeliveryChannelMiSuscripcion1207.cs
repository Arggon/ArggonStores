using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1207: allow Channel=<c>Mi suscripción</c> on SubscriptionConstanciaDeliveries so the
    /// durable in-app view can record Delivered MessageType=Constancia without email.
    /// Expand-only CHECK; flags stay off.
    /// </summary>
    public partial class ExpandConstanciaDeliveryChannelMiSuscripcion1207 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstanciaDeliveries"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstanciaDeliveries_Channel";
                ALTER TABLE public."SubscriptionConstanciaDeliveries"
                    ADD CONSTRAINT "CK_SubscriptionConstanciaDeliveries_Channel"
                    CHECK ("Channel" IN ('Correo electrónico', 'Mi suscripción'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Refuse Down when Mi suscripción rows exist (would violate the narrower CHECK).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM public."SubscriptionConstanciaDeliveries"
                        WHERE "Channel" = 'Mi suscripción'
                    ) THEN
                        RAISE EXCEPTION
                            '#1207 Down refused: Mi suscripción delivery rows exist'
                            USING ERRCODE = 'P0001';
                    END IF;
                    ALTER TABLE public."SubscriptionConstanciaDeliveries"
                        DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstanciaDeliveries_Channel";
                    ALTER TABLE public."SubscriptionConstanciaDeliveries"
                        ADD CONSTRAINT "CK_SubscriptionConstanciaDeliveries_Channel"
                        CHECK ("Channel" IN ('Correo electrónico'));
                END $$;
                """);
        }
    }
}
