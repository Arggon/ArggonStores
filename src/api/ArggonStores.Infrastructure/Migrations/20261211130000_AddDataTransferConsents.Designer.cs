
using System;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    [DbContext(typeof(PosDbContext))]
    [Migration("20261211130000_AddDataTransferConsents")]
    partial class AddDataTransferConsents
    {
        
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
#pragma warning disable 612, 618
            modelBuilder
                .HasAnnotation("ProductVersion", "10.0.15")
                .HasAnnotation("Relational:MaxIdentifierLength", 63);

            NpgsqlModelBuilderExtensions.HasPostgresExtension(modelBuilder, "pg_trgm");
            NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

            modelBuilder.Entity("ArggonStores.Domain.Entities.CashShift", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime?>("AdjustedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("AdjustedByUserId")
                        .HasColumnType("uuid");

                    b.Property<string>("AdjustmentNote")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime?>("ApprovedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("ApprovedByUserId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("CashierId")
                        .HasColumnType("uuid");

                    b.Property<DateTime?>("ClosedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<decimal?>("ClosingBalance")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal?>("Difference")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("ExpectedBalance")
                        .HasColumnType("decimal(18,2)");

                    b.Property<string>("Notes")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime>("OpenedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<decimal>("OpeningBalance")
                        .HasColumnType("decimal(18,2)");

                    b.Property<int>("ReconciliationStatus")
                        .HasColumnType("integer");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<uint>("xmin")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("xid")
                        .HasColumnName("xmin");

                    b.HasKey("Id");

                    b.HasIndex("CashierId");

                    b.HasIndex("Status");

                    b.HasIndex("StoreId");

                    b.HasIndex("CashierId", "StoreId")
                        .IsUnique()
                        .HasFilter("\"Status\" = 0");

                    b.HasIndex("StoreId", "CashierId", "Status");

                    b.ToTable("CashShifts");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.CashTransaction", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("Amount")
                        .HasColumnType("decimal(18,2)");

                    b.Property<Guid>("CashShiftId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Notes")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<Guid?>("ReferenceId")
                        .HasColumnType("uuid");

                    b.Property<string>("ReferenceType")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<int>("Type")
                        .HasColumnType("integer");

                    b.HasKey("Id");

                    b.HasIndex("CashShiftId");

                    b.HasIndex("ReferenceType", "ReferenceId");

                    b.ToTable("CashTransactions");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Category", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<Guid?>("OwnerStoreId")
                        .HasColumnType("uuid");

                    b.Property<short>("OwnerType")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("smallint")
                        .HasDefaultValue((short)2);

                    b.Property<Guid?>("ParentCategoryId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("OwnerStoreId")
                        .HasFilter("\"OwnerStoreId\" IS NOT NULL");

                    b.HasIndex("ParentCategoryId");

                    b.ToTable("Categories", t =>
                        {
                            t.HasCheckConstraint("CK_Categories_OwnerType_OwnerStoreId", "(\"OwnerType\" = 1 AND \"OwnerStoreId\" IS NOT NULL) OR (\"OwnerType\" = 2 AND \"OwnerStoreId\" IS NULL)");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Customer", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Email")
                        .IsRequired()
                        .HasMaxLength(320)
                        .HasColumnType("character varying(320)");

                    b.Property<int>("FailedAccessCount")
                        .HasColumnType("integer");

                    b.Property<string>("FullName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<bool>("IsActive")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true);

                    b.Property<DateTime?>("LockoutEnd")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("PasswordHash")
                        .IsRequired()
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime?>("PasswordResetTokenExpiresAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("PasswordResetTokenHash")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("Phone")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.HasKey("Id");

                    b.HasIndex("Email")
                        .IsUnique();

                    b.ToTable("Customers");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.CustomerAddress", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("City")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<Guid>("CustomerId")
                        .HasColumnType("uuid");

                    b.Property<bool>("IsDefault")
                        .HasColumnType("boolean");

                    b.Property<string>("Label")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<string>("Line1")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("Line2")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("PostalCode")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<string>("StateOrProvince")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.HasKey("Id");

                    b.HasIndex("CustomerId");

                    b.HasIndex("CustomerId", "IsDefault")
                        .IsUnique()
                        .HasFilter("\"IsDefault\" = true");

                    b.ToTable("CustomerAddresses");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.DataTransferConsent", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("ConsentedAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Country")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<Guid?>("CustomerId")
                        .HasColumnType("uuid");

                    b.Property<string>("IpAddress")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("Locale")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)");

                    b.Property<Guid?>("OrderId")
                        .HasColumnType("uuid");

                    b.Property<string>("Provider")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<short>("SubjectKind")
                        .HasColumnType("smallint");

                    b.Property<string>("TextSha256")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character(64)")
                        .IsFixedLength();

                    b.Property<string>("TextVersion")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("UserAgent")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)");

                    b.HasKey("Id");

                    b.HasIndex("CustomerId");

                    b.HasIndex("OrderId");

                    b.HasIndex("StoreId");

                    b.ToTable("DataTransferConsents", null, t =>
                        {
                            t.HasCheckConstraint("CK_DataTransferConsents_Subject", "(\"SubjectKind\" = 1 AND \"CustomerId\" IS NOT NULL AND \"OrderId\" IS NULL AND \"StoreId\" IS NULL) OR (\"SubjectKind\" = 2 AND \"OrderId\" IS NOT NULL AND \"StoreId\" IS NOT NULL) OR (\"SubjectKind\" = 3 AND \"StoreId\" IS NOT NULL AND \"CustomerId\" IS NULL AND \"OrderId\" IS NULL)");

                            t.HasCheckConstraint("CK_DataTransferConsents_SubjectKind", "\"SubjectKind\" IN (1, 2, 3)");

                            t.HasCheckConstraint("CK_DataTransferConsents_TextSha256", "\"TextSha256\" ~ '^[0-9a-f]{64}$'");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceCart", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("CustomerEmail")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid?>("CustomerId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("SubTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("TaxTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("Total")
                        .HasColumnType("decimal(18,2)");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<uint>("Version")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("xid")
                        .HasColumnName("xmin");

                    b.HasKey("Id");

                    b.HasIndex("CustomerId");

                    b.HasIndex("StoreId");

                    b.ToTable("EcommerceCarts", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceCartItem", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<Guid>("EcommerceCartId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("LineSubTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("LineTaxTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("LineTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<string>("ProductName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<decimal>("Quantity")
                        .HasColumnType("decimal(18,3)");

                    b.Property<decimal>("TaxRate")
                        .HasColumnType("decimal(18,4)");

                    b.Property<decimal>("UnitPrice")
                        .HasColumnType("decimal(18,2)");

                    b.HasKey("Id");

                    b.HasIndex("EcommerceCartId");

                    b.ToTable("EcommerceCartItems", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceOrder", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime?>("AttentionRaisedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("AttentionReason")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(0);

                    b.Property<DateTime?>("AttentionResolvedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("AttentionResolvedBy")
                        .HasColumnType("uuid");

                    b.Property<string>("City")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("CustomerEmail")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid?>("CustomerId")
                        .HasColumnType("uuid");

                    b.Property<string>("CustomerName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("CustomerPhone")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<int>("FulfillmentMethod")
                        .HasColumnType("integer");

                    b.Property<string>("Notes")
                        .HasMaxLength(1000)
                        .HasColumnType("character varying(1000)");

                    b.Property<string>("OrderToken")
                        .HasColumnType("text");

                    b.Property<DateTime?>("PaidAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("PaymentMethod")
                        .IsRequired()
                        .HasMaxLength(20)
                        .HasColumnType("character varying(20)");

                    b.Property<int>("PaymentStatus")
                        .HasColumnType("integer");

                    b.Property<string>("PostalCode")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<string>("ProcessedBy")
                        .HasColumnType("text");

                    b.Property<string>("ShippingAddressLine1")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("ShippingAddressLine2")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid>("SourceCartId")
                        .HasColumnType("uuid");

                    b.Property<string>("StateOrProvince")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<bool>("StockReserved")
                        .HasColumnType("boolean");

                    b.Property<DateTime?>("StockRestoredAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("SubTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("TaxTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("Total")
                        .HasColumnType("decimal(18,2)");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("AttentionResolvedBy");

                    b.HasIndex("CustomerId");

                    b.HasIndex("OrderToken")
                        .IsUnique();

                    b.HasIndex("SourceCartId")
                        .IsUnique();

                    b.HasIndex("StoreId");

                    b.HasIndex("StoreId", "AttentionReason")
                        .HasDatabaseName("IX_EcommerceOrders_StoreId_AttentionReason")
                        .HasFilter("\"AttentionReason\" <> 0");

                    b.HasIndex("StoreId", "CreatedAt")
                        .HasDatabaseName("IX_EcommerceOrders_StoreId_CreatedAt_PendingCard")
                        .HasFilter("\"Status\" = 1 AND \"PaymentMethod\" = 'Card'");

                    b.ToTable("EcommerceOrders", null, t =>
                        {
                            t.HasCheckConstraint("CK_EcommerceOrders_AttentionResolvedAfterRaised", "\"AttentionResolvedAt\" IS NULL OR \"AttentionResolvedAt\" >= \"AttentionRaisedAt\"");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceOrderItem", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<Guid>("EcommerceOrderId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("LineSubTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("LineTaxTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("LineTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<string>("ProductName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<decimal>("Quantity")
                        .HasColumnType("decimal(18,3)");

                    b.Property<decimal>("QuantityRestored")
                        .HasColumnType("decimal(18,3)")
                        .HasDefaultValue(0m);

                    b.Property<decimal>("TaxRate")
                        .HasColumnType("decimal(18,4)");

                    b.Property<decimal>("UnitPrice")
                        .HasColumnType("decimal(18,2)");

                    b.HasKey("Id");

                    b.HasIndex("EcommerceOrderId");

                    b.ToTable("EcommerceOrderItems", null, t =>
                        {
                            t.HasCheckConstraint("CK_EcommerceOrderItems_QuantityRestored", "\"QuantityRestored\" >= 0 AND \"QuantityRestored\" <= \"Quantity\"");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EmailSendRecord", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("ErrorCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("IdempotencyKey")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("MaskedTo")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("MessageType")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("ProviderMessageId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "IdempotencyKey")
                        .IsUnique()
                        .HasDatabaseName("UQ_EmailSendRecords_Store_IdempotencyKey");

                    b.ToTable("EmailSendRecords", null, t =>
                        {
                            t.HasCheckConstraint("CK_EmailSendRecords_Status", "\"Status\" IN ('Succeeded','Failed','Unknown')");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FederatedCatalogItem", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Barcode")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<Guid>("ExternalProductId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("FederatedStoreId")
                        .HasColumnType("uuid");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<decimal>("Price")
                        .HasPrecision(18, 2)
                        .HasColumnType("numeric(18,2)");

                    b.Property<decimal>("Stock")
                        .HasPrecision(18, 3)
                        .HasColumnType("numeric(18,3)");

                    b.Property<string>("UnitType")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("Barcode")
                        .HasFilter("\"Barcode\" IS NOT NULL");

                    b.HasIndex("FederatedStoreId", "ExternalProductId")
                        .IsUnique();

                    b.ToTable("FederatedCatalogItems");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FederatedStore", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Address")
                        .IsRequired()
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("ApiKeyHash")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("Email")
                        .HasMaxLength(255)
                        .HasColumnType("character varying(255)");

                    b.Property<string>("Hours")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid>("InstanceId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("LastHeartbeatUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<double?>("Latitude")
                        .HasColumnType("double precision");

                    b.Property<string>("LogoUrl")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<double?>("Longitude")
                        .HasColumnType("double precision");

                    b.Property<string>("Phone")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<string>("PublicStorefrontUrl")
                        .IsRequired()
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime>("RegisteredAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<string>("StoreName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("Subdomain")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("InstanceId")
                        .IsUnique();

                    b.HasIndex("Status", "LastHeartbeatUtc");

                    b.ToTable("FederatedStores");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FiscalArchiveBillingCharge", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("AmountArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<DateTime>("ArchivedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Currency")
                        .IsRequired()
                        .HasMaxLength(3)
                        .HasColumnType("character varying(3)");

                    b.Property<DateOnly>("FiscalYearEnd")
                        .HasColumnType("date");

                    b.Property<Guid>("PlanId")
                        .HasColumnType("uuid");

                    b.Property<string>("ProviderPaymentId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<Guid>("SourceChargeId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("SourceCreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<string>("StoreBillingAddress")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("StoreCuit")
                        .HasMaxLength(11)
                        .HasColumnType("character varying(11)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<string>("StoreLegalName")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("SourceChargeId")
                        .IsUnique()
                        .HasDatabaseName("UQ_FiscalArchiveBillingCharges_SourceChargeId");

                    b.HasIndex("StoreId", "RetainUntil")
                        .HasDatabaseName("IX_FiscalArchiveBillingCharges_StoreId_RetainUntil");

                    b.ToTable("FiscalArchiveBillingCharges", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FiscalArchiveBillingEvent", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("ArchivedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateOnly>("FiscalYearEnd")
                        .HasColumnType("date");

                    b.Property<int?>("FromStatus")
                        .HasColumnType("integer");

                    b.Property<string>("PayloadDigest")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("ProviderReference")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<DateTime>("SourceCreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("SourceEventId")
                        .HasColumnType("uuid");

                    b.Property<string>("StoreBillingAddress")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("StoreCuit")
                        .HasMaxLength(11)
                        .HasColumnType("character varying(11)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<string>("StoreLegalName")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.Property<int>("ToStatus")
                        .HasColumnType("integer");

                    b.HasKey("Id");

                    b.HasIndex("SourceEventId")
                        .IsUnique()
                        .HasDatabaseName("UQ_FiscalArchiveBillingEvents_SourceEventId");

                    b.HasIndex("StoreId", "RetainUntil")
                        .HasDatabaseName("IX_FiscalArchiveBillingEvents_StoreId_RetainUntil");

                    b.ToTable("FiscalArchiveBillingEvents", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FiscalArchiveMpPayment", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("Amount")
                        .HasColumnType("numeric(18,2)");

                    b.Property<DateTime>("ArchivedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("EcommerceOrderId")
                        .HasColumnType("uuid");

                    b.Property<DateOnly>("FiscalYearEnd")
                        .HasColumnType("date");

                    b.Property<string>("Provider")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("ProviderPaymentId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("ProviderReference")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<decimal?>("RefundedAmount")
                        .HasColumnType("numeric(18,2)");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<DateTime>("SourceCreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("SourcePaymentTransactionId")
                        .HasColumnType("uuid");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<string>("StoreBillingAddress")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("StoreCuit")
                        .HasMaxLength(11)
                        .HasColumnType("character varying(11)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<string>("StoreLegalName")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.HasKey("Id");

                    b.HasIndex("SourcePaymentTransactionId")
                        .IsUnique()
                        .HasDatabaseName("UQ_FiscalArchiveMpPayments_SourcePaymentTransactionId")
                        .HasFilter("\"SourcePaymentTransactionId\" IS NOT NULL");

                    b.HasIndex("StoreId", "RetainUntil")
                        .HasDatabaseName("IX_FiscalArchiveMpPayments_StoreId_RetainUntil");

                    b.ToTable("FiscalArchiveMpPayments", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.MercadoPagoOAuthState", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("BrowserNonceHash")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTime?>("ConsumedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("ExpiresAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("StartedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("StateHash")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<string>("TicketHash")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("ExpiresAt");

                    b.HasIndex("StateHash")
                        .IsUnique();

                    b.HasIndex("StoreId");

                    b.HasIndex("TicketHash")
                        .IsUnique();

                    b.HasIndex("UserId");

                    b.ToTable("MercadoPagoOAuthStates");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.MerchantAgreementAcceptance", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("AcceptedAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<short>("AcceptedByRole")
                        .HasColumnType("smallint");

                    b.Property<string>("CheckboxLabelVersion")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<bool>("CheckboxStartedUnticked")
                        .HasColumnType("boolean");

                    b.Property<string>("DocumentSha256")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character(64)")
                        .IsFixedLength();

                    b.Property<short>("DocumentType")
                        .HasColumnType("smallint");

                    b.Property<string>("DocumentVersion")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("IpAddress")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("Locale")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<string>("UserAgent")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "DocumentType", "AcceptedAtUtc")
                        .HasDatabaseName("IX_MerchantAgreementAcceptances_StoreId_DocumentType_AcceptedAtUtc");

                    b.HasIndex("DocumentType", "DocumentVersion", "Locale", "DocumentSha256");

                    b.ToTable("MerchantAgreementAcceptances", null, t =>
                        {
                            t.HasCheckConstraint("CK_MerchantAgreementAcceptances_DocumentType", "\"DocumentType\" IN (1, 2)");

                            t.HasCheckConstraint("CK_MerchantAgreementAcceptances_Locale", "\"Locale\" IN ('es-AR', 'en')");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.MerchantAgreementDocument", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<string>("BodyText")
                        .IsRequired()
                        .HasColumnType("text");

                    b.Property<short>("DocumentType")
                        .HasColumnType("smallint");

                    b.Property<string>("Locale")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)");

                    b.Property<DateTime>("PublishedAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Sha256")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character(64)")
                        .IsFixedLength();

                    b.Property<string>("Version")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.HasKey("Id");

                    b.HasAlternateKey("DocumentType", "Version", "Locale", "Sha256")
                        .HasName("UQ_MerchantAgreementDocuments_Type_Version_Locale_Sha256");

                    b.HasIndex("DocumentType", "Version", "Locale")
                        .IsUnique()
                        .HasDatabaseName("UQ_MerchantAgreementDocuments_Type_Version_Locale");

                    b.ToTable("MerchantAgreementDocuments", null, t =>
                        {
                            t.HasCheckConstraint("CK_MerchantAgreementDocuments_DocumentType", "\"DocumentType\" IN (1, 2)");

                            t.HasCheckConstraint("CK_MerchantAgreementDocuments_Locale", "\"Locale\" IN ('es-AR', 'en')");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.MonotributoTripwireAudit", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("CapArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<string>("CapLabel")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateOnly>("EvaluationDateArt")
                        .HasColumnType("date");

                    b.Property<bool>("IsAnnualized")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<bool>("IsProjection")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<string>("Level")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)");

                    b.Property<decimal>("MetricValueArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<decimal?>("MonthsOfHistory")
                        .HasColumnType("numeric(18,6)");

                    b.Property<decimal>("Ratio")
                        .HasColumnType("numeric(18,6)");

                    b.Property<string>("Track")
                        .IsRequired()
                        .HasMaxLength(48)
                        .HasColumnType("character varying(48)");

                    b.Property<DateOnly>("WindowFromArt")
                        .HasColumnType("date");

                    b.Property<DateOnly>("WindowToArt")
                        .HasColumnType("date");

                    b.HasKey("Id");

                    b.HasIndex("CreatedAtUtc")
                        .HasDatabaseName("IX_MonotributoTripwireAudits_CreatedAtUtc");

                    b.HasIndex("EvaluationDateArt", "Track", "Level")
                        .IsUnique()
                        .HasDatabaseName("UQ_MonotributoTripwireAudits_Day_Track_Level");

                    b.ToTable("MonotributoTripwireAudits", null, t =>
                        {
                            t.HasCheckConstraint("CK_MonotributoTripwireAudits_CapArs", "\"CapArs\" > 0");

                            t.HasCheckConstraint("CK_MonotributoTripwireAudits_Level", "\"Level\" IN ('none','watch','urgent','breach')");

                            t.HasCheckConstraint("CK_MonotributoTripwireAudits_MetricValueArs", "\"MetricValueArs\" >= 0");

                            t.HasCheckConstraint("CK_MonotributoTripwireAudits_MonthsOfHistory", "\"MonthsOfHistory\" IS NULL OR \"MonthsOfHistory\" >= 1");

                            t.HasCheckConstraint("CK_MonotributoTripwireAudits_Ratio", "\"Ratio\" >= 0");

                            t.HasCheckConstraint("CK_MonotributoTripwireAudits_Track", "\"Track\" IN ('recategorization','regime-exit','annualized-recategorization','annualized-regime-exit','projection-recategorization','projection-regime-exit')");

                            t.HasCheckConstraint("CK_MonotributoTripwireAudits_Window", "\"WindowFromArt\" <= \"WindowToArt\"");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OperationalPurgeAuthorization", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("ApprovedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("ApprovedBy")
                        .HasColumnType("uuid");

                    b.Property<DateTime?>("ConsumedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("ExpiresAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<Guid?>("RunId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("StoreId")
                        .HasDatabaseName("IX_OperationalPurgeAuthorizations_StoreId_Unconsumed")
                        .HasFilter("\"ConsumedAt\" IS NULL");

                    b.HasIndex("StoreId", "ExpiresAt")
                        .HasDatabaseName("IX_OperationalPurgeAuthorizations_StoreId_ExpiresAt");

                    b.ToTable("OperationalPurgeAuthorizations", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OperationalPurgeStepAudit", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("ActorOrJobId")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("CorrelationId")
                        .HasColumnType("uuid");

                    b.Property<string>("CountsJson")
                        .HasColumnType("jsonb");

                    b.Property<bool>("DryRun")
                        .HasColumnType("boolean");

                    b.Property<string>("ErrorCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("Step")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<bool>("Success")
                        .HasColumnType("boolean");

                    b.HasKey("Id");

                    b.HasIndex("CorrelationId")
                        .HasDatabaseName("IX_OperationalPurgeStepAudits_CorrelationId");

                    b.HasIndex("StoreId", "At")
                        .HasDatabaseName("IX_OperationalPurgeStepAudits_StoreId_At");

                    b.ToTable("OperationalPurgeStepAudits", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OrderAttentionHistory", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<short>("Event")
                        .HasColumnType("smallint");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uuid");

                    b.Property<string>("ProviderPaymentId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<int>("Reason")
                        .HasColumnType("integer");

                    b.Property<Guid?>("ResolvedBy")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("OrderId", "CreatedAt")
                        .HasDatabaseName("IX_OrderAttentionHistory_OrderId_CreatedAt");

                    b.ToTable("OrderAttentionHistory", null, t =>
                        {
                            t.HasCheckConstraint("CK_OrderAttentionHistory_Event", "\"Event\" IN (1, 2)");

                            t.HasCheckConstraint("CK_OrderAttentionHistory_Reason", "\"Reason\" <> 0");

                            t.HasCheckConstraint("CK_OrderAttentionHistory_ResolvedBy", "(\"Event\" = 2) = (\"ResolvedBy\" IS NOT NULL)");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OrderWithdrawalRequest", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("BuyerEmail")
                        .IsRequired()
                        .HasMaxLength(320)
                        .HasColumnType("character varying(320)");

                    b.Property<string>("BuyerName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("ClaimCode")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)");

                    b.Property<string>("InternalNotes")
                        .HasMaxLength(1000)
                        .HasColumnType("character varying(1000)");

                    b.Property<DateTime>("MerchantResponseDeadlineAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uuid");

                    b.Property<string>("Reason")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<decimal?>("RefundedAmount")
                        .HasColumnType("numeric");

                    b.Property<string>("RejectionReason")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime>("RequestedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("ResolvedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("OrderId");

                    b.HasIndex("StoreId", "ClaimCode")
                        .IsUnique();

                    b.HasIndex("StoreId", "OrderId");

                    b.ToTable("OrderWithdrawalRequests");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PaymentTransaction", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("Amount")
                        .HasColumnType("decimal(18,2)");

                    b.Property<DateTime?>("CompletedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("EcommerceOrderId")
                        .HasColumnType("uuid");

                    b.Property<string>("Provider")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<string>("ProviderInitPoint")
                        .HasColumnType("text");

                    b.Property<string>("ProviderPaymentId")
                        .HasColumnType("text");

                    b.Property<string>("ProviderReference")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("ProviderStatus")
                        .HasColumnType("text");

                    b.Property<DateTime?>("ProviderStatusAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<decimal?>("RefundedAmount")
                        .HasColumnType("decimal(18,2)");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("EcommerceOrderId");

                    b.HasIndex("StoreId")
                        .HasDatabaseName("IX_PaymentTransactions_StoreId");

                    b.HasIndex("StoreId", "EcommerceOrderId")
                        .HasDatabaseName("IX_PaymentTransactions_StoreId_EcommerceOrderId");

                    b.ToTable("PaymentTransactions", null, t =>
                        {
                            t.HasCheckConstraint("CK_PaymentTransactions_RefundedAmount", "\"RefundedAmount\" IS NULL OR (\"RefundedAmount\" >= 0 AND \"RefundedAmount\" <= \"Amount\")");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformAudit", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("AcrsSummary")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)");

                    b.Property<string>("Action")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("ActorOid")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("ActorTid")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("AfterJson")
                        .HasColumnType("jsonb");

                    b.Property<string>("AmrSummary")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateTime>("AtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<long?>("AuthTime")
                        .HasColumnType("bigint");

                    b.Property<string>("BeforeJson")
                        .HasColumnType("jsonb");

                    b.Property<Guid>("CorrelationId")
                        .HasColumnType("uuid");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)");

                    b.Property<string>("ResourceId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("ResourceType")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.HasKey("Id");

                    b.HasIndex("ActorOid")
                        .HasDatabaseName("IX_PlatformAudits_ActorOid");

                    b.HasIndex("ActorTid")
                        .HasDatabaseName("IX_PlatformAudits_ActorTid");

                    b.HasIndex("AtUtc")
                        .HasDatabaseName("IX_PlatformAudits_AtUtc");

                    b.HasIndex("CorrelationId")
                        .HasDatabaseName("IX_PlatformAudits_CorrelationId");

                    b.HasIndex("ResourceType", "ResourceId", "AtUtc")
                        .HasDatabaseName("IX_PlatformAudits_Resource_AtUtc");

                    b.ToTable("PlatformAudits", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformFiscalIssuer", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<int>("AutomatedRecePointOfSale")
                        .HasColumnType("integer");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Cuit")
                        .IsRequired()
                        .HasMaxLength(11)
                        .HasColumnType("character varying(11)");

                    b.Property<int>("DefaultCbteTipo")
                        .HasColumnType("integer");

                    b.Property<int>("DefaultCreditNoteCbteTipo")
                        .HasColumnType("integer");

                    b.Property<string>("DefaultInvoiceLetter")
                        .IsRequired()
                        .HasMaxLength(1)
                        .HasColumnType("character varying(1)");

                    b.Property<string>("Environment")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean");

                    b.Property<string>("IssuingMode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("IvaCondition")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<string>("KeyVaultCertName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("KeyVaultCertVersion")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("LegalName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)");

                    b.Property<int>("ManualPointOfSale")
                        .HasColumnType("integer");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<uint>("xmin")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("xid")
                        .HasColumnName("xmin");

                    b.HasKey("Id");

                    b.HasIndex("Code")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformFiscalIssuers_Code");

                    b.HasIndex("Environment")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformFiscalIssuers_ActivePerEnvironment")
                        .HasFilter("\"IsActive\" = TRUE");

                    b.ToTable("PlatformFiscalIssuers", null, t =>
                        {
                            t.HasCheckConstraint("CK_PlatformFiscalIssuers_DistinctPointOfSale", "\"ManualPointOfSale\" <> \"AutomatedRecePointOfSale\"");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionCreditNote", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("AmountArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<string>("ArcaRequestXml")
                        .HasColumnType("text");

                    b.Property<string>("ArcaResponseXml")
                        .HasColumnType("text");

                    b.Property<string>("ArcaResultCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("Cae")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<DateOnly?>("CaeFchVto")
                        .HasColumnType("date");

                    b.Property<DateOnly?>("CbteFch")
                        .HasColumnType("date");

                    b.Property<long?>("CbteNro")
                        .HasColumnType("bigint");

                    b.Property<int?>("CbteTipo")
                        .HasColumnType("integer");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Currency")
                        .IsRequired()
                        .HasMaxLength(3)
                        .HasColumnType("character varying(3)");

                    b.Property<string>("Environment")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<string>("ExternalRefundId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateOnly>("FiscalYearEnd")
                        .HasColumnType("date");

                    b.Property<Guid>("IssuerId")
                        .HasColumnType("uuid");

                    b.Property<string>("IssuingMode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("LastConsultResponseXml")
                        .HasColumnType("text");

                    b.Property<DateTime?>("LastConsultedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<bool>("LegalHold")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<string>("Observations")
                        .HasMaxLength(2048)
                        .HasColumnType("character varying(2048)");

                    b.Property<Guid>("OriginalInvoiceId")
                        .HasColumnType("uuid");

                    b.Property<string>("PdfBlobUri")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)");

                    b.Property<int?>("PtoVta")
                        .HasColumnType("integer");

                    b.Property<string>("QrJson")
                        .HasColumnType("text");

                    b.Property<string>("QrUrl")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)");

                    b.Property<int>("Reason")
                        .HasColumnType("integer");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<uint>("xmin")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("xid")
                        .HasColumnName("xmin");

                    b.HasKey("Id");

                    b.HasAlternateKey("Id", "StoreId")
                        .HasName("AK_PlatformSubscriptionCreditNotes_Id_StoreId");

                    b.HasIndex("ExternalRefundId")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubscriptionCreditNotes_ExternalRefundId")
                        .HasFilter("\"ExternalRefundId\" IS NOT NULL");

                    b.HasIndex("LegalHold")
                        .HasDatabaseName("IX_PlatformSubscriptionCreditNotes_LegalHold");

                    b.HasIndex("OriginalInvoiceId")
                        .HasDatabaseName("IX_PlatformSubscriptionCreditNotes_OriginalInvoiceId");

                    b.HasIndex("StoreId")
                        .HasDatabaseName("IX_PlatformSubscriptionCreditNotes_StoreId");

                    b.HasIndex("IssuerId", "Environment", "PtoVta", "CbteTipo", "CbteNro")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubscriptionCreditNotes_ArcaNumber")
                        .HasFilter("\"CbteNro\" IS NOT NULL");

                    b.ToTable("PlatformSubscriptionCreditNotes", null, t =>
                        {
                            t.HasCheckConstraint("CK_PlatformSubCN_ArcaRequestXmlMax", "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubCN_ArcaResponseXmlMax", "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubCN_LastConsultXmlMax", "octet_length(COALESCE(\"LastConsultResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubCN_NumberedRequireCbteNro", "\"Status\" NOT IN (1, 2, 5) OR \"CbteNro\" IS NOT NULL");

                            t.HasCheckConstraint("CK_PlatformSubCN_UnknownRequiresCbteNro", "\"Status\" <> 5 OR \"CbteNro\" IS NOT NULL");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionCreditNoteAttempt", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("ArcaRequestXml")
                        .HasColumnType("text");

                    b.Property<string>("ArcaResponseXml")
                        .HasColumnType("text");

                    b.Property<string>("AttemptKey")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<long>("AttemptedCbteNro")
                        .HasColumnType("bigint");

                    b.Property<string>("ConsultResponseXml")
                        .HasColumnType("text");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("CreditNoteId")
                        .HasColumnType("uuid");

                    b.Property<DateOnly>("FiscalYearEnd")
                        .HasColumnType("date");

                    b.Property<bool>("LegalHold")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<int>("Outcome")
                        .HasColumnType("integer");

                    b.Property<int>("ReasonCode")
                        .HasColumnType("integer");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("CreatedAt")
                        .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_CreatedAt");

                    b.HasIndex("LegalHold")
                        .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_LegalHold");

                    b.HasIndex("StoreId")
                        .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_StoreId");

                    b.HasIndex("CreditNoteId", "AttemptKey")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubCnAtt_CreditNote_AttemptKey");

                    b.HasIndex("CreditNoteId", "StoreId");

                    b.HasIndex("StoreId", "RetainUntil")
                        .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_StoreId_RetainUntil");

                    b.ToTable("PlatformSubscriptionCreditNoteAttempts", null, t =>
                        {
                            t.HasCheckConstraint("CK_PlatformSubCnAtt_CbteNroPos", "\"AttemptedCbteNro\" > 0");

                            t.HasCheckConstraint("CK_PlatformSubCnAtt_ConsultXmlMax", "octet_length(COALESCE(\"ConsultResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubCnAtt_ReqXmlMax", "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubCnAtt_RespXmlMax", "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubCnAtt_RetainUntilOnOrAfterFye", "\"RetainUntil\" >= \"FiscalYearEnd\"");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionInvoice", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("AmountArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<string>("ArcaRequestXml")
                        .HasColumnType("text");

                    b.Property<string>("ArcaResponseXml")
                        .HasColumnType("text");

                    b.Property<string>("ArcaResultCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("AuthorizedPaymentId")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("Cae")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<DateOnly?>("CaeFchVto")
                        .HasColumnType("date");

                    b.Property<DateOnly?>("CbteFch")
                        .HasColumnType("date");

                    b.Property<long?>("CbteNro")
                        .HasColumnType("bigint");

                    b.Property<int?>("CbteTipo")
                        .HasColumnType("integer");

                    b.Property<int?>("CondicionIvaReceptorId")
                        .HasColumnType("integer");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<decimal>("CreditedAmountArs")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("numeric(18,2)")
                        .HasDefaultValue(0m);

                    b.Property<string>("Currency")
                        .IsRequired()
                        .HasMaxLength(3)
                        .HasColumnType("character varying(3)");

                    b.Property<string>("Environment")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<DateOnly>("FiscalYearEnd")
                        .HasColumnType("date");

                    b.Property<Guid>("IssuerId")
                        .HasColumnType("uuid");

                    b.Property<string>("IssuingMode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("LastConsultResponseXml")
                        .HasColumnType("text");

                    b.Property<DateTime?>("LastConsultedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<bool>("LegalHold")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<string>("Observations")
                        .HasMaxLength(2048)
                        .HasColumnType("character varying(2048)");

                    b.Property<string>("PdfBlobUri")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)");

                    b.Property<int?>("PtoVta")
                        .HasColumnType("integer");

                    b.Property<string>("QrJson")
                        .HasColumnType("text");

                    b.Property<string>("QrUrl")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)");

                    b.Property<string>("ReceiverDocNro")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<string>("ReceiverDocTipo")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)");

                    b.Property<string>("ReceiverIvaCondition")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<string>("ReceiverName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("SubscriptionChargeId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("SubscriptionInvoiceHookId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<uint>("xmin")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("xid")
                        .HasColumnName("xmin");

                    b.HasKey("Id");

                    b.HasAlternateKey("Id", "StoreId")
                        .HasName("AK_PlatformSubscriptionInvoices_Id_StoreId");

                    b.HasIndex("AuthorizedPaymentId")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubscriptionInvoices_AuthorizedPaymentId");

                    b.HasIndex("LegalHold")
                        .HasDatabaseName("IX_PlatformSubscriptionInvoices_LegalHold");

                    b.HasIndex("StoreId")
                        .HasDatabaseName("IX_PlatformSubscriptionInvoices_StoreId");

                    b.HasIndex("StoreSubscriptionId");

                    b.HasIndex("SubscriptionChargeId")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubscriptionInvoices_SubscriptionChargeId");

                    b.HasIndex("SubscriptionInvoiceHookId")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubscriptionInvoices_SubscriptionInvoiceHookId");

                    b.HasIndex("IssuerId", "Environment", "PtoVta", "CbteTipo", "CbteNro")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubscriptionInvoices_ArcaNumber")
                        .HasFilter("\"CbteNro\" IS NOT NULL");

                    b.ToTable("PlatformSubscriptionInvoices", null, t =>
                        {
                            t.HasCheckConstraint("CK_PlatformSubInv_ArcaRequestXmlMax", "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubInv_ArcaResponseXmlMax", "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubInv_LastConsultXmlMax", "octet_length(COALESCE(\"LastConsultResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubInv_NumberedRequireCbteNro", "\"Status\" NOT IN (1, 2, 5) OR \"CbteNro\" IS NOT NULL");

                            t.HasCheckConstraint("CK_PlatformSubInv_UnknownRequiresCbteNro", "\"Status\" <> 5 OR \"CbteNro\" IS NOT NULL");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionInvoiceAttempt", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("ArcaRequestXml")
                        .HasColumnType("text");

                    b.Property<string>("ArcaResponseXml")
                        .HasColumnType("text");

                    b.Property<string>("AttemptKey")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<long>("AttemptedCbteNro")
                        .HasColumnType("bigint");

                    b.Property<string>("ConsultResponseXml")
                        .HasColumnType("text");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateOnly>("FiscalYearEnd")
                        .HasColumnType("date");

                    b.Property<Guid>("InvoiceId")
                        .HasColumnType("uuid");

                    b.Property<bool>("LegalHold")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<int>("Outcome")
                        .HasColumnType("integer");

                    b.Property<int>("ReasonCode")
                        .HasColumnType("integer");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("CreatedAt")
                        .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_CreatedAt");

                    b.HasIndex("LegalHold")
                        .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_LegalHold");

                    b.HasIndex("StoreId")
                        .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_StoreId");

                    b.HasIndex("InvoiceId", "AttemptKey")
                        .IsUnique()
                        .HasDatabaseName("UQ_PlatformSubInvAtt_Invoice_AttemptKey");

                    b.HasIndex("InvoiceId", "StoreId");

                    b.HasIndex("StoreId", "RetainUntil")
                        .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_StoreId_RetainUntil");

                    b.ToTable("PlatformSubscriptionInvoiceAttempts", null, t =>
                        {
                            t.HasCheckConstraint("CK_PlatformSubInvAtt_CbteNroPos", "\"AttemptedCbteNro\" > 0");

                            t.HasCheckConstraint("CK_PlatformSubInvAtt_ConsultXmlMax", "octet_length(COALESCE(\"ConsultResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubInvAtt_ReqXmlMax", "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubInvAtt_RespXmlMax", "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");

                            t.HasCheckConstraint("CK_PlatformSubInvAtt_RetainUntilOnOrAfterFye", "\"RetainUntil\" >= \"FiscalYearEnd\"");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Product", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<Guid>("CategoryId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Description")
                        .HasMaxLength(1000)
                        .HasColumnType("character varying(1000)");

                    b.Property<bool>("IsActive")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true);

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<Guid?>("OwnerStoreId")
                        .HasColumnType("uuid");

                    b.Property<short>("OwnerType")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("smallint")
                        .HasDefaultValue((short)2);

                    b.Property<bool>("Perishable")
                        .HasColumnType("boolean");

                    b.Property<decimal>("TaxRate")
                        .HasColumnType("decimal(18,4)");

                    b.Property<int>("UnitType")
                        .HasColumnType("integer");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("Barcode")
                        .IsUnique();

                    b.HasIndex("CategoryId");

                    b.HasIndex("OwnerStoreId")
                        .HasFilter("\"OwnerStoreId\" IS NOT NULL");

                    b.ToTable("Products", t =>
                        {
                            t.HasCheckConstraint("CK_Products_OwnerType_OwnerStoreId", "(\"OwnerType\" = 1 AND \"OwnerStoreId\" IS NOT NULL) OR (\"OwnerType\" = 2 AND \"OwnerStoreId\" IS NULL)");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.ProductImage", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("ContentType")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<byte[]>("Data")
                        .IsRequired()
                        .HasColumnType("bytea");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer");

                    b.HasKey("Id");

                    b.HasIndex("ProductId");

                    b.ToTable("ProductImages", null, t =>
                        {
                            t.HasCheckConstraint("CK_ProductImages_SortOrder", "\"SortOrder\" >= 0 AND \"SortOrder\" < 8");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.ProductPriceHistory", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("ChangedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("ChangedByUserId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("Price")
                        .HasColumnType("decimal(18,2)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("ChangedAt")
                        .IsDescending();

                    b.HasIndex("ChangedByUserId");

                    b.HasIndex("StoreId");

                    b.HasIndex("ProductId", "StoreId");

                    b.ToTable("ProductPriceHistories");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.RefreshToken", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("CustomerId")
                        .HasColumnType("uuid");

                    b.Property<string>("DeviceFingerprint")
                        .HasColumnType("text");

                    b.Property<DateTime>("ExpiresAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("ReplacedByTokenHash")
                        .HasColumnType("text");

                    b.Property<DateTime?>("RevokedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("SubjectType")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(0);

                    b.Property<string>("TokenHash")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<Guid?>("UserId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("TokenHash");

                    b.HasIndex("UserId");

                    b.HasIndex("CustomerId", "SubjectType");

                    b.HasIndex("UserId", "SubjectType");

                    b.ToTable("RefreshTokens");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Sale", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("CashTendered")
                        .HasColumnType("decimal(18,2)");

                    b.Property<Guid?>("CashierId")
                        .HasColumnType("uuid");

                    b.Property<string>("CashierName")
                        .HasColumnType("text");

                    b.Property<decimal>("ChangeGiven")
                        .HasColumnType("decimal(18,2)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("CustomerDocument")
                        .HasMaxLength(20)
                        .HasColumnType("character varying(20)");

                    b.Property<Guid?>("CustomerId")
                        .HasColumnType("uuid");

                    b.Property<string>("CustomerName")
                        .HasMaxLength(120)
                        .HasColumnType("character varying(120)");

                    b.Property<Guid>("ExternalId")
                        .HasColumnType("uuid");

                    b.Property<Guid?>("OrderId")
                        .HasColumnType("uuid");

                    b.Property<string>("PaymentMethod")
                        .IsRequired()
                        .HasMaxLength(20)
                        .HasColumnType("character varying(20)");

                    b.Property<string>("ReceiptNumber")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<string>("Source")
                        .HasColumnType("text");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("SubTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("TaxTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal>("Total")
                        .HasColumnType("decimal(18,2)");

                    b.HasKey("Id");

                    b.HasIndex("CashierId");

                    b.HasIndex("ExternalId")
                        .IsUnique()
                        .HasDatabaseName("IX_Sales_ExternalId");

                    b.HasIndex("OrderId")
                        .IsUnique()
                        .HasDatabaseName("IX_Sales_OrderId")
                        .HasFilter("\"OrderId\" IS NOT NULL");

                    b.HasIndex("StoreId");

                    b.HasIndex("CustomerId", "CreatedAt");

                    b.HasIndex("StoreId", "CreatedAt");

                    b.HasIndex("StoreId", "ReceiptNumber")
                        .IsUnique();

                    b.ToTable("Sales");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SaleItem", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<decimal>("LineTotal")
                        .HasColumnType("decimal(18,2)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<string>("ProductName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<decimal>("Quantity")
                        .HasColumnType("decimal(18,3)");

                    b.Property<Guid>("SaleId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("TaxRate")
                        .HasColumnType("decimal(18,4)");

                    b.Property<decimal>("UnitPrice")
                        .HasColumnType("decimal(18,2)");

                    b.Property<decimal?>("Weight")
                        .HasColumnType("decimal(18,3)");

                    b.HasKey("Id");

                    b.HasIndex("SaleId");

                    b.ToTable("SaleItems");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StockMovement", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("EcommerceOrderId")
                        .HasColumnType("uuid");

                    b.Property<string>("Notes")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<decimal>("Quantity")
                        .HasColumnType("decimal(18,3)");

                    b.Property<int>("Reason")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(0);

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<int>("Type")
                        .HasColumnType("integer");

                    b.Property<Guid?>("UserId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("CreatedAt")
                        .IsDescending();

                    b.HasIndex("ProductId");

                    b.HasIndex("StoreId");

                    b.HasIndex("UserId");

                    b.HasIndex("EcommerceOrderId", "ProductId", "Reason")
                        .IsUnique()
                        .HasDatabaseName("IX_StockMovements_EcommerceOrderId_ProductId_Reason")
                        .HasFilter("\"Reason\" = 1");

                    b.ToTable("StockMovements", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Store", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateOnly?>("ActivityStartDate")
                        .HasColumnType("date");

                    b.Property<string>("Address")
                        .IsRequired()
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Cuit")
                        .HasMaxLength(11)
                        .HasColumnType("character varying(11)");

                    b.Property<string>("Email")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("FooterMessage")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("GrossIncomeNumber")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<string>("Hours")
                        .HasMaxLength(1000)
                        .HasColumnType("character varying(1000)");

                    b.Property<bool>("IsActive")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true);

                    b.Property<string>("IvaCondition")
                        .HasMaxLength(30)
                        .HasColumnType("character varying(30)");

                    b.Property<double?>("Latitude")
                        .HasColumnType("double precision");

                    b.Property<bool>("LegalHold")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<string>("LegalHoldClearReason")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateTime?>("LegalHoldClearedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("LegalHoldClearedBy")
                        .HasColumnType("uuid");

                    b.Property<int?>("LegalHoldReasonCode")
                        .HasColumnType("integer");

                    b.Property<DateTime?>("LegalHoldSetAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("LegalHoldSetBy")
                        .HasColumnType("uuid");

                    b.Property<string>("LegalName")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("LogoUrl")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<double?>("Longitude")
                        .HasColumnType("double precision");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("Phone")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<int?>("ReceptorCondicionIvaId")
                        .HasColumnType("integer");

                    b.Property<string>("ReceptorConditionKey")
                        .HasMaxLength(30)
                        .HasColumnType("character varying(30)");

                    b.Property<string>("ReceptorDocNro")
                        .HasMaxLength(11)
                        .HasColumnType("character varying(11)");

                    b.Property<int?>("ReceptorDocTipo")
                        .HasColumnType("integer");

                    b.Property<string>("ReceptorName")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<int>("ReceptorProfileVersion")
                        .HasColumnType("integer");

                    b.Property<DateTime?>("ReceptorUpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Subdomain")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("LegalHold")
                        .HasDatabaseName("IX_Stores_LegalHold")
                        .HasFilter("\"LegalHold\" = TRUE");

                    b.HasIndex("Subdomain")
                        .IsUnique();

                    b.ToTable("Stores");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreCustomer", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("DocumentNumber")
                        .HasMaxLength(20)
                        .HasColumnType("character varying(20)");

                    b.Property<string>("Email")
                        .HasMaxLength(254)
                        .HasColumnType("character varying(254)");

                    b.Property<string>("FullName")
                        .IsRequired()
                        .HasMaxLength(120)
                        .HasColumnType("character varying(120)");

                    b.Property<string>("Notes")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("Phone")
                        .HasMaxLength(40)
                        .HasColumnType("character varying(40)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "Email")
                        .IsUnique()
                        .HasFilter("\"Email\" IS NOT NULL");

                    b.HasIndex("StoreId", "FullName");

                    b.ToTable("StoreCustomers");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreInventory", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<int>("MinStock")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(10);

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("bytea");

                    b.Property<decimal>("Stock")
                        .HasColumnType("decimal(18,3)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("ProductId");

                    b.HasIndex("StoreId", "ProductId")
                        .IsUnique();

                    b.ToTable("StoreInventories");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreLegalHoldEvent", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<int>("Action")
                        .HasColumnType("integer");

                    b.Property<Guid>("Actor")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("ClearReason")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<int?>("ReasonCode")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "At")
                        .HasDatabaseName("IX_StoreLegalHoldEvents_StoreId_At");

                    b.ToTable("StoreLegalHoldEvents", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreOperationalPurgeState", b =>
                {
                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid?>("ConsumedAuthorizationId")
                        .HasColumnType("uuid");

                    b.Property<string>("CountsJson")
                        .HasColumnType("jsonb");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("ExportCompletedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("LastCompletedStep")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateTime>("PurgeEligibleAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<DateTime>("SuspendedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("StoreId");

                    b.HasIndex("Status", "PurgeEligibleAt")
                        .HasDatabaseName("IX_StoreOperationalPurgeStates_Status_PurgeEligibleAt");

                    b.ToTable("StoreOperationalPurgeStates", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreProduct", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("AddedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<bool>("IsActive")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true);

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("ProductId");

                    b.HasIndex("StoreId", "ProductId")
                        .IsUnique();

                    b.ToTable("StoreProducts");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreProductPrice", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("Price")
                        .HasColumnType("decimal(18,2)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("ProductId");

                    b.HasIndex("StoreId", "ProductId")
                        .IsUnique();

                    b.ToTable("StoreProductPrices");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreSettings", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<bool>("DeliveryEnabled")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true);

                    b.Property<string>("FederationApiKeyEncrypted")
                        .HasMaxLength(2000)
                        .HasColumnType("character varying(2000)");

                    b.Property<Guid?>("FederationInstanceId")
                        .HasColumnType("uuid");

                    b.Property<string>("FederationLastError")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime?>("FederationLastSyncedAtUtc")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("FederationPublicStorefrontUrl")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("MercadoPagoAccessTokenEncrypted")
                        .HasMaxLength(2000)
                        .HasColumnType("character varying(2000)");

                    b.Property<DateTime?>("MercadoPagoAuthorizedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("MercadoPagoCollectorId")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<bool?>("MercadoPagoEnabled")
                        .HasColumnType("boolean");

                    b.Property<string>("MercadoPagoMode")
                        .HasMaxLength(20)
                        .HasColumnType("character varying(20)");

                    b.Property<string>("MercadoPagoPublicKey")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<string>("MercadoPagoRefreshTokenEncrypted")
                        .HasMaxLength(2000)
                        .HasColumnType("character varying(2000)");

                    b.Property<string>("MercadoPagoSellerEmail")
                        .HasMaxLength(320)
                        .HasColumnType("character varying(320)");

                    b.Property<DateTime?>("MercadoPagoUpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("MercadoPagoUserId")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<string>("MercadoPagoWebhookSecretEncrypted")
                        .HasMaxLength(2000)
                        .HasColumnType("character varying(2000)");

                    b.Property<bool>("RequireIndependentApprover")
                        .HasColumnType("boolean");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<string>("Timezone")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<uint>("Version")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("xid")
                        .HasColumnName("xmin");

                    b.HasKey("Id");

                    b.HasIndex("MercadoPagoUserId")
                        .IsUnique()
                        .HasDatabaseName("UX_StoreSettings_MercadoPagoUserId")
                        .HasFilter("\"MercadoPagoUserId\" IS NOT NULL");

                    b.HasIndex("StoreId")
                        .IsUnique();

                    b.ToTable("StoreSettings");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreSubscription", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<int?>("AccessMode")
                        .HasColumnType("integer");

                    b.Property<DateTime?>("BandChangeEffectiveAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("BandDowngradeCountedPeriodStart")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("BandDowngradeStreak")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(0);

                    b.Property<DateTime?>("BandNoticeSentAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("CancelReason")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTime?>("CancelledAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("CurrentPeriodEnd")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("CurrentPeriodStart")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("ExternalReference")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<decimal?>("Gmv90Ars")
                        .HasColumnType("numeric(18,2)");

                    b.Property<int?>("GraceKind")
                        .HasColumnType("integer");

                    b.Property<DateTime?>("GraceStartedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("MpCardIdLast4")
                        .HasMaxLength(4)
                        .HasColumnType("character varying(4)");

                    b.Property<string>("MpPayerId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("MpPreapprovalId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<Guid?>("PendingPlanId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("PlanId")
                        .HasColumnType("uuid");

                    b.Property<DateTime?>("ReadOnlySince")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid?>("SuggestedPlanId")
                        .HasColumnType("uuid");

                    b.Property<DateTime?>("SuspendedSince")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("TrialEndsAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("TrialStartedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("VolumePeriodEnd")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("VolumePeriodStart")
                        .HasColumnType("timestamp with time zone");

                    b.Property<decimal?>("VolumeSnapshotArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<DateOnly?>("VolumeWindowEnd")
                        .HasColumnType("date");

                    b.Property<DateOnly?>("VolumeWindowStart")
                        .HasColumnType("date");

                    b.Property<uint>("xmin")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("xid")
                        .HasColumnName("xmin");

                    b.HasKey("Id");

                    b.HasAlternateKey("Id", "StoreId")
                        .HasName("AK_StoreSubscriptions_Id_StoreId");

                    b.HasIndex("ExternalReference")
                        .IsUnique()
                        .HasDatabaseName("UQ_StoreSubscriptions_ExternalReference");

                    b.HasIndex("MpPreapprovalId")
                        .IsUnique()
                        .HasDatabaseName("IX_StoreSubscriptions_MpPreapprovalId")
                        .HasFilter("\"MpPreapprovalId\" IS NOT NULL");

                    b.HasIndex("PendingPlanId");

                    b.HasIndex("PlanId");

                    b.HasIndex("StoreId")
                        .IsUnique()
                        .HasDatabaseName("UQ_StoreSubscriptions_StoreId");

                    b.HasIndex("SuggestedPlanId");

                    b.HasIndex("SuspendedSince")
                        .HasDatabaseName("IX_StoreSubscriptions_PurgeEligibility")
                        .HasFilter("\"Status\" = 5");

                    b.HasIndex("Status", "TrialEndsAt")
                        .HasDatabaseName("IX_StoreSubscriptions_LifecycleSweep")
                        .HasFilter("\"Status\" IN (0, 2, 3, 4, 5)");

                    b.ToTable("StoreSubscriptions", null, t =>
                        {
                            t.HasCheckConstraint("CK_StoreSubscriptions_AccessMode", "(\"Status\" <> 2 AND \"AccessMode\" IS NULL) OR (\"Status\" = 2 AND \"AccessMode\" IN (0, 1))");

                            t.HasCheckConstraint("CK_StoreSubscriptions_Status", "\"Status\" IN (0, 1, 2, 3, 4, 5, 6)");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreSubscriptionEvent", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int?>("FromStatus")
                        .HasColumnType("integer");

                    b.Property<string>("PayloadDigest")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("ProviderReference")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.Property<int>("ToStatus")
                        .HasColumnType("integer");

                    b.HasKey("Id");

                    b.HasIndex("StoreId");

                    b.HasIndex("StoreSubscriptionId", "CreatedAt");

                    b.ToTable("StoreSubscriptionEvents", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionCancellationRequest", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("HandledAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime>("HandlingDeadlineAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<string>("MpPreapprovalId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("Note")
                        .HasMaxLength(500)
                        .HasColumnType("character varying(500)");

                    b.Property<DateTime>("RequestedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("RequestedByUserId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.Property<string>("TramiteId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.HasKey("Id");

                    b.HasAlternateKey("Id", "StoreId")
                        .HasName("AK_SubscriptionCancellationRequests_Id_StoreId");

                    b.HasIndex("TramiteId")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubscriptionCancellationRequests_TramiteId");

                    b.HasIndex("StoreSubscriptionId", "StoreId");

                    b.HasIndex("StoreId", "Kind", "RequestedAt")
                        .HasDatabaseName("IX_SubscriptionCancellationRequests_Store_Kind_RequestedAt");

                    b.ToTable("SubscriptionCancellationRequests", null, t =>
                        {
                            t.HasCheckConstraint("CK_SubscriptionCancellationRequests_Kind", "\"Kind\" IN ('Baja','Arrepentimiento')");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionCharge", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("AmountArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Currency")
                        .IsRequired()
                        .HasMaxLength(3)
                        .HasColumnType("character varying(3)");

                    b.Property<decimal?>("Gmv90Ars")
                        .HasColumnType("numeric(18,2)");

                    b.Property<bool>("NcPending")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<Guid>("PlanId")
                        .HasColumnType("uuid");

                    b.Property<string>("ProviderPaymentId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<bool>("RefundPending")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false);

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateOnly?>("WindowEnd")
                        .HasColumnType("date");

                    b.Property<DateOnly?>("WindowStart")
                        .HasColumnType("date");

                    b.HasKey("Id");

                    b.HasIndex("Id")
                        .HasDatabaseName("IX_SubscriptionCharges_RefundPendingApproved")
                        .HasFilter("\"RefundPending\" = TRUE AND \"Status\" = 'Approved'");

                    b.HasIndex("PlanId");

                    b.HasIndex("ProviderPaymentId")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubscriptionCharges_ProviderPaymentId")
                        .HasFilter("\"ProviderPaymentId\" IS NOT NULL");

                    b.HasIndex("StoreId");

                    b.HasIndex("StoreSubscriptionId");

                    b.ToTable("SubscriptionCharges", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionChargeRefundAttempt", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("AmountArs")
                        .HasPrecision(18, 2)
                        .HasColumnType("numeric(18,2)");

                    b.Property<Guid?>("CancellationRequestId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("ErrorCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<int>("FailureCount")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(0);

                    b.Property<string>("IdempotencyKey")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("MpRefundId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("ProviderPaymentId")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateTime?>("RequestedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("SettledAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("SubscriptionChargeId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("IdempotencyKey")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubChargeRefundAtt_IdempotencyKey");

                    b.HasIndex("StoreId")
                        .HasDatabaseName("IX_SubChargeRefundAtt_StoreId");

                    b.HasIndex("SubscriptionChargeId")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubChargeRefundAtt_Charge_Open")
                        .HasFilter("\"Status\" IN (0, 1, 4)");

                    b.HasIndex("Status", "CreatedAt", "Id")
                        .HasDatabaseName("IX_SubChargeRefundAtt_OverdueSweep")
                        .HasFilter("\"Status\" IN (0, 1, 3, 4)");

                    b.ToTable("SubscriptionChargeRefundAttempts", null, t =>
                        {
                            t.HasCheckConstraint("CK_SubChargeRefundAtt_AmountPos", "\"AmountArs\" > 0");

                            t.HasCheckConstraint("CK_SubChargeRefundAtt_FailureCountNonNeg", "\"FailureCount\" >= 0");

                            t.HasCheckConstraint("CK_SubChargeRefundAtt_Status", "\"Status\" IN (0, 1, 2, 3, 4)");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionConstancia", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<Guid>("CancellationRequestId")
                        .HasColumnType("uuid");

                    b.Property<string>("Channel")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<string>("ContentBody")
                        .IsRequired()
                        .HasMaxLength(8000)
                        .HasColumnType("character varying(8000)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("DecidedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("DeliveryStatus")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<DateTime>("DueByAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("EffectiveAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<bool>("LegalHold")
                        .HasColumnType("boolean");

                    b.Property<DateTime>("RequestedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateOnly>("RetainUntil")
                        .HasColumnType("date");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.Property<string>("TemplateKey")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<string>("TramiteId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<int>("Version")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(1);

                    b.HasKey("Id");

                    b.HasAlternateKey("Id", "StoreId")
                        .HasName("AK_SubscriptionConstancias_Id_StoreId");

                    b.HasIndex("LegalHold")
                        .HasDatabaseName("IX_SubscriptionConstancias_LegalHold")
                        .HasFilter("\"LegalHold\" = TRUE");

                    b.HasIndex("TramiteId")
                        .HasDatabaseName("IX_SubscriptionConstancias_TramiteId");

                    b.HasIndex("CancellationRequestId", "StoreId");

                    b.HasIndex("CancellationRequestId", "Version")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubscriptionConstancias_CancellationRequestId_Version");

                    b.HasIndex("DueByAt", "Id")
                        .HasDatabaseName("IX_SubscriptionConstancias_OverdueSweep")
                        .HasFilter("\"DeliveryStatus\" = 'Pending'");

                    b.HasIndex("StoreId", "RetainUntil")
                        .HasDatabaseName("IX_SubscriptionConstancias_StoreId_RetainUntil");

                    b.HasIndex("StoreSubscriptionId", "StoreId");

                    b.HasIndex("TramiteId", "Version")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubscriptionConstancias_TramiteId_Version");

                    b.ToTable("SubscriptionConstancias", null, t =>
                        {
                            t.HasCheckConstraint("CK_SubscriptionConstancias_Channel", "\"Channel\" IN ('Pendiente')");

                            t.HasCheckConstraint("CK_SubscriptionConstancias_DeliveryStatus", "\"DeliveryStatus\" IN ('Pending')");

                            t.HasCheckConstraint("CK_SubscriptionConstancias_Kind", "\"Kind\" IN ('Baja','Arrepentimiento')");

                            t.HasCheckConstraint("CK_SubscriptionConstancias_RetainUntil_GeCreatedArt", "\"RetainUntil\" >= (((\"CreatedAt\" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date + INTERVAL '5 years')::date)");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionConstanciaDelivery", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<string>("Channel")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<Guid>("ConstanciaId")
                        .HasColumnType("uuid");

                    b.Property<Guid?>("EmailSendRecordId")
                        .HasColumnType("uuid");

                    b.Property<string>("MessageType")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<DateTime>("OccurredAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Outcome")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("EmailSendRecordId");

                    b.HasIndex("StoreId");

                    b.HasIndex("ConstanciaId", "StoreId", "MessageType")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubscriptionConstanciaDeliveries_Delivered")
                        .HasFilter("\"Outcome\" = 'Delivered'");

                    b.HasIndex("ConstanciaId", "StoreId", "OccurredAt")
                        .HasDatabaseName("IX_SubscriptionConstanciaDeliveries_Constancia_OccurredAt");

                    b.ToTable("SubscriptionConstanciaDeliveries", null, t =>
                        {
                            t.HasCheckConstraint("CK_SubscriptionConstanciaDeliveries_Channel", "\"Channel\" IN ('Correo electrónico','Mi suscripción')");

                            t.HasCheckConstraint("CK_SubscriptionConstanciaDeliveries_MessageType", "\"MessageType\" IN ('Acuse','Constancia')");

                            t.HasCheckConstraint("CK_SubscriptionConstanciaDeliveries_Outcome", "\"Outcome\" IN ('Delivered','Unknown','Failed')");
                        });
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionInvoiceHook", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("AmountArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<string>("AuthorizedPaymentId")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("FiscalDocumentId")
                        .HasColumnType("uuid");

                    b.Property<DateOnly?>("InvoiceDateOverride")
                        .HasColumnType("date");

                    b.Property<string>("LastErrorCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTime?>("ReceptorRequeuedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("StoreSubscriptionId")
                        .HasColumnType("uuid");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("AuthorizedPaymentId")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubscriptionInvoiceHooks_AuthorizedPaymentId");

                    b.HasIndex("CreatedAt")
                        .HasDatabaseName("IX_SubscriptionInvoiceHooks_NeedsReceptor")
                        .HasFilter("\"Status\" = 3");

                    b.HasIndex("StoreId");

                    b.HasIndex("StoreSubscriptionId");

                    b.HasIndex("UpdatedAt")
                        .HasDatabaseName("IX_SubscriptionInvoiceHooks_Pending")
                        .HasFilter("\"Status\" = 0");

                    b.ToTable("SubscriptionInvoiceHooks", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionPlan", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<decimal>("AmountArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<int>("Cadence")
                        .HasColumnType("integer");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Currency")
                        .IsRequired()
                        .HasMaxLength(3)
                        .HasColumnType("character varying(3)");

                    b.Property<string>("DisplayName")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<bool>("IsPublished")
                        .HasColumnType("boolean");

                    b.Property<bool>("IsSelfServe")
                        .HasColumnType("boolean");

                    b.Property<string>("LimitsJson")
                        .HasColumnType("jsonb");

                    b.Property<string>("MpPreapprovalPlanId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<decimal?>("VolumeMaxArs")
                        .HasColumnType("numeric(18,2)");

                    b.Property<decimal>("VolumeMinArs")
                        .HasColumnType("numeric(18,2)");

                    b.HasKey("Id");

                    b.HasIndex("Code")
                        .IsUnique()
                        .HasDatabaseName("UQ_SubscriptionPlans_Code");

                    b.ToTable("SubscriptionPlans", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.User", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("FullName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<bool>("IsActive")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true);

                    b.Property<string>("PasswordHash")
                        .IsRequired()
                        .HasColumnType("text");

                    b.Property<int>("Role")
                        .HasColumnType("integer");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<string>("Username")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.HasKey("Id");

                    b.HasIndex("StoreId");

                    b.HasIndex("Username")
                        .IsUnique();

                    b.ToTable("Users");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.WebhookEvent", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uuid");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("LastError")
                        .HasColumnType("text");

                    b.Property<string>("LastProviderState")
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<DateTime?>("LockedUntil")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("NextRetryAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTime?>("ProcessedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Provider")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<string>("ProviderReference")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)");

                    b.Property<string>("RawPayload")
                        .IsRequired()
                        .HasColumnType("text");

                    b.Property<int>("RequeueCount")
                        .HasColumnType("integer");

                    b.Property<bool>("RequeueRequested")
                        .HasColumnType("boolean");

                    b.Property<int>("RetryCount")
                        .HasColumnType("integer");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uuid");

                    b.Property<DateTime?>("UpdatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("Provider", "ProviderReference")
                        .IsUnique()
                        .HasDatabaseName("UQ_WebhookEvents_Provider_ProviderReference_PlatformNullStore")
                        .HasFilter("\"StoreId\" IS NULL");

                    b.HasIndex("StoreId", "NextRetryAt")
                        .HasFilter("\"Status\" = 0");

                    b.HasIndex("Provider", "StoreId", "ProviderReference")
                        .IsUnique();

                    b.ToTable("WebhookEvents", (string)null);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.CashShift", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.User", "Cashier")
                        .WithMany()
                        .HasForeignKey("CashierId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", "Store")
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("Cashier");

                    b.Navigation("Store");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.CashTransaction", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.CashShift", "CashShift")
                        .WithMany("Transactions")
                        .HasForeignKey("CashShiftId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("CashShift");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Category", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("OwnerStoreId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("ArggonStores.Domain.Entities.Category", "ParentCategory")
                        .WithMany("Children")
                        .HasForeignKey("ParentCategoryId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.Navigation("ParentCategory");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.CustomerAddress", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Customer", "Customer")
                        .WithMany("Addresses")
                        .HasForeignKey("CustomerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("Customer");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.DataTransferConsent", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Customer", null)
                        .WithMany()
                        .HasForeignKey("CustomerId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.HasOne("ArggonStores.Domain.Entities.EcommerceOrder", null)
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceCart", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Customer", "Customer")
                        .WithMany()
                        .HasForeignKey("CustomerId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.Navigation("Customer");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceCartItem", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.EcommerceCart", "Cart")
                        .WithMany("Items")
                        .HasForeignKey("EcommerceCartId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("Cart");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceOrder", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.User", null)
                        .WithMany()
                        .HasForeignKey("AttentionResolvedBy")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("ArggonStores.Domain.Entities.Customer", "Customer")
                        .WithMany()
                        .HasForeignKey("CustomerId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.Navigation("Customer");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceOrderItem", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.EcommerceOrder", "Order")
                        .WithMany("Items")
                        .HasForeignKey("EcommerceOrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("Order");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EmailSendRecord", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FederatedCatalogItem", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.FederatedStore", "FederatedStore")
                        .WithMany("CatalogItems")
                        .HasForeignKey("FederatedStoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("FederatedStore");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FiscalArchiveBillingCharge", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FiscalArchiveBillingEvent", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FiscalArchiveMpPayment", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.MercadoPagoOAuthState", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.User", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.MerchantAgreementAcceptance", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.MerchantAgreementDocument", null)
                        .WithMany()
                        .HasForeignKey("DocumentType", "DocumentVersion", "Locale", "DocumentSha256")
                        .HasPrincipalKey("DocumentType", "Version", "Locale", "Sha256")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_MerchantAgreementAcceptances_PublishedDocument");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OperationalPurgeAuthorization", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OperationalPurgeStepAudit", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OrderAttentionHistory", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.EcommerceOrder", null)
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.OrderWithdrawalRequest", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.EcommerceOrder", null)
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PaymentTransaction", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.EcommerceOrder", "Order")
                        .WithMany("PaymentTransactions")
                        .HasForeignKey("EcommerceOrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.Navigation("Order");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionCreditNote", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.PlatformFiscalIssuer", null)
                        .WithMany()
                        .HasForeignKey("IssuerId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.PlatformSubscriptionInvoice", null)
                        .WithMany()
                        .HasForeignKey("OriginalInvoiceId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionCreditNoteAttempt", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.PlatformSubscriptionCreditNote", null)
                        .WithMany()
                        .HasForeignKey("CreditNoteId", "StoreId")
                        .HasPrincipalKey("Id", "StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionInvoice", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.PlatformFiscalIssuer", null)
                        .WithMany()
                        .HasForeignKey("IssuerId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.StoreSubscription", null)
                        .WithMany()
                        .HasForeignKey("StoreSubscriptionId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionCharge", null)
                        .WithMany()
                        .HasForeignKey("SubscriptionChargeId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionInvoiceHook", null)
                        .WithMany()
                        .HasForeignKey("SubscriptionInvoiceHookId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.PlatformSubscriptionInvoiceAttempt", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.PlatformSubscriptionInvoice", null)
                        .WithMany()
                        .HasForeignKey("InvoiceId", "StoreId")
                        .HasPrincipalKey("Id", "StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Product", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Category", "Category")
                        .WithMany("Products")
                        .HasForeignKey("CategoryId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("OwnerStoreId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.Navigation("Category");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.ProductImage", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Product", null)
                        .WithMany()
                        .HasForeignKey("ProductId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.ProductPriceHistory", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.User", null)
                        .WithMany()
                        .HasForeignKey("ChangedByUserId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("ArggonStores.Domain.Entities.Product", null)
                        .WithMany()
                        .HasForeignKey("ProductId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.RefreshToken", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Customer", "Customer")
                        .WithMany()
                        .HasForeignKey("CustomerId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.HasOne("ArggonStores.Domain.Entities.User", "User")
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.Navigation("Customer");

                    b.Navigation("User");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Sale", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.User", "Cashier")
                        .WithMany()
                        .HasForeignKey("CashierId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("ArggonStores.Domain.Entities.StoreCustomer", null)
                        .WithMany()
                        .HasForeignKey("CustomerId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.Navigation("Cashier");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SaleItem", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Sale", "Sale")
                        .WithMany("Items")
                        .HasForeignKey("SaleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("Sale");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StockMovement", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Product", "Product")
                        .WithMany("StockMovements")
                        .HasForeignKey("ProductId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.HasOne("ArggonStores.Domain.Entities.User", "User")
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.Navigation("Product");

                    b.Navigation("User");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreCustomer", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreInventory", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Product", null)
                        .WithMany()
                        .HasForeignKey("ProductId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreLegalHoldEvent", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreOperationalPurgeState", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreProduct", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Product", "Product")
                        .WithMany("StoreProducts")
                        .HasForeignKey("ProductId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("Product");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreProductPrice", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Product", null)
                        .WithMany()
                        .HasForeignKey("ProductId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreSettings", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreSubscription", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionPlan", null)
                        .WithMany()
                        .HasForeignKey("PendingPlanId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionPlan", null)
                        .WithMany()
                        .HasForeignKey("PlanId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionPlan", null)
                        .WithMany()
                        .HasForeignKey("SuggestedPlanId")
                        .OnDelete(DeleteBehavior.Restrict);
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.StoreSubscriptionEvent", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.StoreSubscription", null)
                        .WithMany()
                        .HasForeignKey("StoreSubscriptionId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionCancellationRequest", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.StoreSubscription", null)
                        .WithMany()
                        .HasForeignKey("StoreSubscriptionId", "StoreId")
                        .HasPrincipalKey("Id", "StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionCharge", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionPlan", null)
                        .WithMany()
                        .HasForeignKey("PlanId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.StoreSubscription", null)
                        .WithMany()
                        .HasForeignKey("StoreSubscriptionId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionChargeRefundAttempt", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionCharge", null)
                        .WithMany()
                        .HasForeignKey("SubscriptionChargeId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionConstancia", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionCancellationRequest", null)
                        .WithMany()
                        .HasForeignKey("CancellationRequestId", "StoreId")
                        .HasPrincipalKey("Id", "StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.StoreSubscription", null)
                        .WithMany()
                        .HasForeignKey("StoreSubscriptionId", "StoreId")
                        .HasPrincipalKey("Id", "StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionConstanciaDelivery", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.EmailSendRecord", null)
                        .WithMany()
                        .HasForeignKey("EmailSendRecordId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.SubscriptionConstancia", null)
                        .WithMany()
                        .HasForeignKey("ConstanciaId", "StoreId")
                        .HasPrincipalKey("Id", "StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.SubscriptionInvoiceHook", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("ArggonStores.Domain.Entities.StoreSubscription", null)
                        .WithMany()
                        .HasForeignKey("StoreSubscriptionId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.User", b =>
                {
                    b.HasOne("ArggonStores.Domain.Entities.Store", "Store")
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.Navigation("Store");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.CashShift", b =>
                {
                    b.Navigation("Transactions");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Category", b =>
                {
                    b.Navigation("Children");

                    b.Navigation("Products");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Customer", b =>
                {
                    b.Navigation("Addresses");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceCart", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.EcommerceOrder", b =>
                {
                    b.Navigation("Items");

                    b.Navigation("PaymentTransactions");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.FederatedStore", b =>
                {
                    b.Navigation("CatalogItems");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Product", b =>
                {
                    b.Navigation("StockMovements");

                    b.Navigation("StoreProducts");
                });

            modelBuilder.Entity("ArggonStores.Domain.Entities.Sale", b =>
                {
                    b.Navigation("Items");
                });
#pragma warning restore 612, 618
        }
    }
}
