using System.Reflection;
using System.Linq.Expressions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ArggonStores.Infrastructure.Data.Configurations.Billing;
using ArggonStores.Infrastructure.Data.Configurations.Federation;
using ArggonStores.Infrastructure.Data.Configurations.Retention;
using ArggonStores.Infrastructure.Data.Configurations.PlatformAdmin;

namespace ArggonStores.Infrastructure.Data;

public class PosDbContext : DbContext
{
    private readonly ITenantContext? _tenant;

    internal PosDbContext(DbContextOptions<PosDbContext> options)
        : base(options)
    {
        _tenant = null;
    }

    public PosDbContext(DbContextOptions<PosDbContext> options, ITenantContext tenant)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        _tenant = tenant;
    }

    internal ITenantContext? TenantContext => _tenant;

    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<MercadoPagoOAuthState> MercadoPagoOAuthStates => Set<MercadoPagoOAuthState>();
    public DbSet<EcommerceCart> EcommerceCarts => Set<EcommerceCart>();
    public DbSet<EcommerceCartItem> EcommerceCartItems => Set<EcommerceCartItem>();
    public DbSet<EcommerceOrder> EcommerceOrders => Set<EcommerceOrder>();
    public DbSet<OrderAttentionHistory> OrderAttentionHistory => Set<OrderAttentionHistory>();
    public DbSet<MerchantAgreementAcceptance> MerchantAgreementAcceptances => Set<MerchantAgreementAcceptance>();
    public DbSet<MerchantAgreementDocument> MerchantAgreementDocuments => Set<MerchantAgreementDocument>();
    public DbSet<EcommerceOrderItem> EcommerceOrderItems => Set<EcommerceOrderItem>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<StoreProduct> StoreProducts => Set<StoreProduct>();
    public DbSet<StoreInventory> StoreInventories => Set<StoreInventory>();
    public DbSet<StoreProductPrice> StoreProductPrices => Set<StoreProductPrice>();
    public DbSet<ProductPriceHistory> ProductPriceHistories => Set<ProductPriceHistory>();
    public DbSet<CashShift> CashShifts => Set<CashShift>();
    public DbSet<CashTransaction> CashTransactions => Set<CashTransaction>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();
    public DbSet<StoreSettings> StoreSettings => Set<StoreSettings>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<StoreCustomer> StoreCustomers => Set<StoreCustomer>();
    public DbSet<OrderWithdrawalRequest> OrderWithdrawalRequests => Set<OrderWithdrawalRequest>();
    public DbSet<DataTransferConsent> DataTransferConsents => Set<DataTransferConsent>();

    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<StoreSubscription> StoreSubscriptions => Set<StoreSubscription>();
    public DbSet<StoreSubscriptionEvent> StoreSubscriptionEvents => Set<StoreSubscriptionEvent>();
    public DbSet<SubscriptionInvoiceHook> SubscriptionInvoiceHooks => Set<SubscriptionInvoiceHook>();
    public DbSet<SubscriptionCharge> SubscriptionCharges => Set<SubscriptionCharge>();
    public DbSet<SubscriptionChargeRefundAttempt> SubscriptionChargeRefundAttempts => Set<SubscriptionChargeRefundAttempt>();
    public DbSet<SubscriptionCancellationRequest> SubscriptionCancellationRequests => Set<SubscriptionCancellationRequest>();
    public DbSet<SubscriptionConstancia> SubscriptionConstancias => Set<SubscriptionConstancia>();
    public DbSet<SubscriptionConstanciaDelivery> SubscriptionConstanciaDeliveries => Set<SubscriptionConstanciaDelivery>();
    public DbSet<EmailSendRecord> EmailSendRecords => Set<EmailSendRecord>();
    public DbSet<PlatformFiscalIssuer> PlatformFiscalIssuers => Set<PlatformFiscalIssuer>();
    public DbSet<PlatformSubscriptionInvoice> PlatformSubscriptionInvoices => Set<PlatformSubscriptionInvoice>();
    public DbSet<PlatformSubscriptionCreditNote> PlatformSubscriptionCreditNotes => Set<PlatformSubscriptionCreditNote>();
    public DbSet<PlatformSubscriptionInvoiceAttempt> PlatformSubscriptionInvoiceAttempts => Set<PlatformSubscriptionInvoiceAttempt>();
    public DbSet<PlatformSubscriptionCreditNoteAttempt> PlatformSubscriptionCreditNoteAttempts => Set<PlatformSubscriptionCreditNoteAttempt>();
    public DbSet<StoreOperationalPurgeState> StoreOperationalPurgeStates => Set<StoreOperationalPurgeState>();
    public DbSet<FiscalArchiveBillingCharge> FiscalArchiveBillingCharges => Set<FiscalArchiveBillingCharge>();
    public DbSet<FiscalArchiveBillingEvent> FiscalArchiveBillingEvents => Set<FiscalArchiveBillingEvent>();
    public DbSet<FiscalArchiveMpPayment> FiscalArchiveMpPayments => Set<FiscalArchiveMpPayment>();
    public DbSet<StoreLegalHoldEvent> StoreLegalHoldEvents => Set<StoreLegalHoldEvent>();
    public DbSet<OperationalPurgeStepAudit> OperationalPurgeStepAudits => Set<OperationalPurgeStepAudit>();
    public DbSet<OperationalPurgeAuthorization> OperationalPurgeAuthorizations => Set<OperationalPurgeAuthorization>();
    public DbSet<PlatformAudit> PlatformAudits => Set<PlatformAudit>();
    public DbSet<MonotributoTripwireAudit> MonotributoTripwireAudits => Set<MonotributoTripwireAudit>();
    public DbSet<FederatedStore> FederatedStores => Set<FederatedStore>();
    public DbSet<FederatedCatalogItem> FederatedCatalogItems => Set<FederatedCatalogItem>();

    internal static readonly ValueConverter<Price, decimal> PriceToDecimal = new(
        price => price.Value,
        value => new Price(value));

    internal static readonly ValueConverter<TaxRate, decimal> TaxRateToDecimal = new(
        taxRate => taxRate.Value,
        value => new TaxRate(value));

    internal static readonly ValueConverter<Quantity, decimal> QuantityToDecimal = new(
        quantity => quantity.Value,
        value => new Quantity(value));

    internal static readonly ValueConverter<Email, string> EmailToString = new(
        email => email.Value,
        value => new Email(value));

    internal static readonly ValueConverter<Phone, string> PhoneToString = new(
        phone => phone.Value,
        value => new Phone(value));


    private bool TenantFilterBypass => _tenant is null || _tenant.IsPlatform;

    private Guid TenantFilterStoreId
    {
        get
        {
            if (_tenant is null || _tenant.IsPlatform)
            {
                return Guid.Empty;
            }

            if (_tenant.HasStore)
            {
                return _tenant.StoreId;
            }

            throw new InvalidOperationException(
                "No store tenant is set on ITenantContext for a filtered query. Call RunAs(storeId, reason) or RunAsPlatform(reason) before querying ITenantScoped sets.");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);

            entity.Property(p => p.Barcode)
                .IsRequired()
                .HasMaxLength(50);

            entity.HasIndex(p => p.Barcode)
                .IsUnique();

            entity.HasIndex(p => p.OwnerStoreId)
                .HasFilter("\"OwnerStoreId\" IS NOT NULL");
            entity.Property(p => p.OwnerType)
                .HasColumnType("smallint")
                .HasDefaultValue(OwnerType.Platform);
            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(p => p.OwnerStoreId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(t => t.HasCheckConstraint(
                "CK_Products_OwnerType_OwnerStoreId",
                "(\"OwnerType\" = 1 AND \"OwnerStoreId\" IS NOT NULL) OR (\"OwnerType\" = 2 AND \"OwnerStoreId\" IS NULL)"));

            entity.Property(p => p.Name)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(p => p.Description)
                .HasMaxLength(1000);

            entity.Property(p => p.TaxRate)
                .HasColumnType("decimal(18,4)");

            entity.Property(p => p.UnitType)
                .HasConversion<int>();

            entity.Property(p => p.IsActive)
                .HasDefaultValue(true);

            entity.Property(p => p.CreatedAt)
                .IsRequired();

            entity.Property(p => p.UpdatedAt)
                .IsRequired();

            entity.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProductImage>(entity =>
        {
            entity.ToTable("ProductImages");

            entity.HasKey(i => i.Id);

            entity.Property(i => i.Data)
                .IsRequired();

            entity.Property(i => i.ContentType)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(i => i.SortOrder)
                .IsRequired();

            entity.Property(i => i.CreatedAt)
                .IsRequired();

            entity.HasIndex(i => i.ProductId);

            entity.HasOne<Product>()
                .WithMany()
                .HasForeignKey(i => i.ProductId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_ProductImages_SortOrder",
                "\"SortOrder\" >= 0 AND \"SortOrder\" < 8"));
        });

        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.ToTable("StockMovements");

            entity.HasKey(sm => sm.Id);

            entity.Property(sm => sm.Quantity)
                .HasColumnType("decimal(18,3)");

            entity.Property(sm => sm.Type)
                .HasConversion<int>();

            entity.Property(sm => sm.CreatedAt)
                .IsRequired();

            entity.Property(sm => sm.Notes)
                .HasMaxLength(500);

            entity.HasIndex(sm => sm.ProductId);
            entity.HasIndex(sm => sm.StoreId);

            entity.Property(sm => sm.Reason)
                .HasConversion<int>()
                .HasDefaultValue(StockMovementReason.Unspecified)
                .HasSentinel(StockMovementReason.Unspecified);

            entity.HasIndex(sm => new { sm.EcommerceOrderId, sm.ProductId, sm.Reason })
                .HasDatabaseName(StockMovement.OrderStockRestoreUniqueIndexName)
                .IsUnique()
                .HasFilter($"\"Reason\" = {(int)StockMovementReason.OrderStockRestore}");

            entity.HasIndex(sm => sm.CreatedAt)
                .IsDescending(true);

            entity.HasOne(sm => sm.Product)
                .WithMany(p => p.StockMovements)
                .HasForeignKey(sm => sm.ProductId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(sm => sm.User)
                .WithMany()
                .HasForeignKey(sm => sm.UserId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(sm => sm.StoreId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasKey(c => c.Id);

            entity.HasIndex(c => c.OwnerStoreId)
                .HasFilter("\"OwnerStoreId\" IS NOT NULL");
            entity.Property(c => c.OwnerType)
                .HasColumnType("smallint")
                .HasDefaultValue(OwnerType.Platform);
            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(c => c.OwnerStoreId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(t => t.HasCheckConstraint(
                "CK_Categories_OwnerType_OwnerStoreId",
                "(\"OwnerType\" = 1 AND \"OwnerStoreId\" IS NOT NULL) OR (\"OwnerType\" = 2 AND \"OwnerStoreId\" IS NULL)"));

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(100);


            entity.HasOne(c => c.ParentCategory)
                .WithMany(c => c.Children)
                .HasForeignKey(c => c.ParentCategoryId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Username)
                .IsRequired()
                .HasMaxLength(100);

            entity.HasIndex(u => u.Username)
                .IsUnique();

            entity.Property(u => u.PasswordHash)
                .IsRequired();

            entity.Property(u => u.FullName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(u => u.Role)
                .HasConversion<int>();

            entity.HasIndex(u => u.StoreId);

            entity.HasOne(u => u.Store)
                .WithMany()
                .HasForeignKey(u => u.StoreId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            entity.Property(u => u.IsActive)
                .HasDefaultValue(true);

            entity.Property(u => u.CreatedAt)
                .IsRequired();
        });

        modelBuilder.Entity<MercadoPagoOAuthState>(entity =>
        {
            entity.HasKey(s => s.Id);

            entity.Property(s => s.TicketHash)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(s => s.TicketHash)
                .IsUnique();

            entity.Property(s => s.StateHash)
                .HasMaxLength(64);

            entity.HasIndex(s => s.StateHash)
                .IsUnique();

            entity.Property(s => s.BrowserNonceHash)
                .HasMaxLength(64);

            entity.HasIndex(s => s.ExpiresAt);

            entity.Property(s => s.CreatedAt).IsRequired();
            entity.Property(s => s.ExpiresAt).IsRequired();

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(s => s.StoreId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(rt => rt.Id);

            entity.Property(rt => rt.TokenHash)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(rt => rt.TokenHash);

            entity.HasIndex(rt => rt.UserId);

            entity.HasIndex(rt => new { rt.UserId, rt.SubjectType });

            entity.HasIndex(rt => new { rt.CustomerId, rt.SubjectType });

            entity.HasOne(rt => rt.User)
                .WithMany()
                .HasForeignKey(rt => rt.UserId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(rt => rt.Customer)
                .WithMany()
                .HasForeignKey(rt => rt.CustomerId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Property(rt => rt.CreatedAt)
                .IsRequired();

            entity.Property(rt => rt.ExpiresAt)
                .IsRequired();

            entity.Property(rt => rt.SubjectType)
                .HasConversion<int>()
                .HasDefaultValue(RefreshTokenSubjectType.Staff);
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Email)
                .IsRequired()
                .HasMaxLength(320);

            entity.HasIndex(c => c.Email)
                .IsUnique();

            entity.Property(c => c.PasswordHash)
                .IsRequired()
                .HasMaxLength(500);

            entity.Property(c => c.FullName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(c => c.Phone)
                .HasMaxLength(50);

            entity.Property(c => c.IsActive)
                .HasDefaultValue(true);

            entity.Property(c => c.CreatedAt)
                .IsRequired();

            entity.Property(c => c.PasswordResetTokenHash)
                .HasMaxLength(64);

            entity.Property(c => c.PasswordResetTokenExpiresAt);

            entity.HasMany(c => c.Addresses)
                .WithOne(a => a.Customer)
                .HasForeignKey(a => a.CustomerId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderWithdrawalRequest>(entity =>
        {
            entity.HasKey(w => w.Id);
            entity.Property(w => w.BuyerName).IsRequired().HasMaxLength(200);
            entity.Property(w => w.BuyerEmail).IsRequired().HasMaxLength(320);
            entity.Property(w => w.ClaimCode).IsRequired().HasMaxLength(16);
            entity.Property(w => w.Reason).HasMaxLength(500);
            entity.Property(w => w.RejectionReason).HasMaxLength(500);
            entity.Property(w => w.InternalNotes).HasMaxLength(1000);
            entity.HasIndex(w => new { w.StoreId, w.ClaimCode }).IsUnique();
            entity.HasIndex(w => new { w.StoreId, w.OrderId });
            entity.HasOne<EcommerceOrder>()
                .WithMany()
                .HasForeignKey(w => w.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DataTransferConsent>(entity =>
        {
            entity.ToTable("DataTransferConsents", t =>
            {
                t.HasCheckConstraint(
                    "CK_DataTransferConsents_SubjectKind",
                    "\"SubjectKind\" IN (1, 2, 3)");
                t.HasCheckConstraint(
                    "CK_DataTransferConsents_Subject",
                    "(\"SubjectKind\" = 1 AND \"CustomerId\" IS NOT NULL AND \"OrderId\" IS NULL AND \"StoreId\" IS NULL)"
                    + " OR (\"SubjectKind\" = 2 AND \"OrderId\" IS NOT NULL AND \"StoreId\" IS NOT NULL)"
                    + " OR (\"SubjectKind\" = 3 AND \"StoreId\" IS NOT NULL AND \"CustomerId\" IS NULL AND \"OrderId\" IS NULL)");
                t.HasCheckConstraint(
                    "CK_DataTransferConsents_TextSha256",
                    "\"TextSha256\" ~ '^[0-9a-f]{64}$'");
            });

            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).ValueGeneratedNever();
            entity.Property(c => c.SubjectKind).HasConversion<short>();
            entity.Property(c => c.Provider).IsRequired().HasMaxLength(DataTransferConsent.ProviderMaxLength);
            entity.Property(c => c.Country).IsRequired().HasMaxLength(DataTransferConsent.CountryMaxLength);
            entity.Property(c => c.TextVersion).IsRequired().HasMaxLength(DataTransferConsent.TextVersionMaxLength);
            entity.Property(c => c.TextSha256).IsRequired().HasMaxLength(DataTransferConsent.Sha256HexLength).IsFixedLength();
            entity.Property(c => c.Locale).IsRequired().HasMaxLength(DataTransferConsent.LocaleMaxLength);
            entity.Property(c => c.ConsentedAtUtc).IsRequired();
            entity.Property(c => c.IpAddress).HasMaxLength(DataTransferConsent.IpAddressMaxLength);
            entity.Property(c => c.UserAgent).HasMaxLength(DataTransferConsent.UserAgentMaxLength);

            entity.HasOne<Customer>()
                .WithMany()
                .HasForeignKey(c => c.CustomerId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<EcommerceOrder>()
                .WithMany()
                .HasForeignKey(c => c.OrderId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(c => c.StoreId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CustomerAddress>(entity =>
        {
            entity.HasKey(a => a.Id);

            entity.Property(a => a.Label)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(a => a.Line1)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(a => a.Line2)
                .HasMaxLength(200);

            entity.Property(a => a.City)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(a => a.StateOrProvince)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(a => a.PostalCode)
                .HasMaxLength(50);

            entity.HasIndex(a => a.CustomerId);

            entity.HasIndex(a => new { a.CustomerId, a.IsDefault })
                .IsUnique()
                .HasFilter("\"IsDefault\" = true");
        });

        modelBuilder.Entity<EcommerceOrder>(entity =>
        {
            entity.HasIndex(o => o.CustomerId);

            entity.HasOne(o => o.Customer)
                .WithMany()
                .HasForeignKey(o => o.CustomerId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EcommerceCart>(entity =>
        {
            entity.HasIndex(c => c.CustomerId);

            entity.HasOne(c => c.Customer)
                .WithMany()
                .HasForeignKey(c => c.CustomerId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Sale>(entity =>
        {
            entity.HasKey(s => s.Id);

            entity.HasIndex(s => s.StoreId);

            entity.HasIndex(s => new { s.StoreId, s.CreatedAt });

            entity.Property(s => s.ExternalId)
                .IsRequired();

            entity.HasIndex(s => s.ExternalId)
                .IsUnique()
                .HasDatabaseName(Sale.ExternalIdUniqueIndexName);

            entity.HasIndex(s => s.OrderId)
                .IsUnique()
                .HasFilter("\"OrderId\" IS NOT NULL")
                .HasDatabaseName(Sale.OrderIdUniqueIndexName);

            entity.Property(s => s.ReceiptNumber)
                .IsRequired()
                .HasMaxLength(50);

            entity.HasIndex(s => new { s.StoreId, s.ReceiptNumber })
                .IsUnique();

            entity.Property(s => s.CustomerName).HasMaxLength(StoreCustomer.FullNameMaxLength);
            entity.Property(s => s.CustomerDocument).HasMaxLength(StoreCustomer.DocumentMaxLength);
            entity.HasIndex(s => new { s.CustomerId, s.CreatedAt });
            entity.HasOne<StoreCustomer>()
                .WithMany()
                .HasForeignKey(s => s.CustomerId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.Property(s => s.SubTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.TaxTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.Total)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.CashTendered)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.ChangeGiven)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.PaymentMethod)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(s => s.Status)
                .HasConversion<int>();

            entity.Property(s => s.CreatedAt)
                .IsRequired();

            entity.HasOne(s => s.Cashier)
                .WithMany()
                .HasForeignKey(s => s.CashierId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(s => s.Items)
                .WithOne(si => si.Sale)
                .HasForeignKey(si => si.SaleId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SaleItem>(entity =>
        {
            entity.HasKey(si => si.Id);

            entity.Property(si => si.ProductName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(si => si.Barcode)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(si => si.UnitPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(si => si.Quantity)
                .HasColumnType("decimal(18,3)");

            entity.Property(si => si.TaxRate)
                .HasColumnType("decimal(18,4)");

            entity.Property(si => si.LineTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(si => si.Weight)
                .HasColumnType("decimal(18,3)");
        });

        modelBuilder.Entity<EcommerceCart>(entity =>
        {
            entity.ToTable("EcommerceCarts");

            entity.HasKey(c => c.Id);

            entity.HasIndex(c => c.StoreId);

            entity.Property(c => c.CustomerEmail)
                .HasMaxLength(200);

            entity.Property(c => c.SubTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(c => c.TaxTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(c => c.Total)
                .HasColumnType("decimal(18,2)");

            entity.Property(c => c.CreatedAt)
                .IsRequired();

            entity.Property(c => c.UpdatedAt)
                .IsRequired();

            entity.Property(c => c.Version)
                .IsRowVersion();

            entity.HasMany(c => c.Items)
                .WithOne(i => i.Cart)
                .HasForeignKey(i => i.EcommerceCartId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EcommerceCartItem>(entity =>
        {
            entity.ToTable("EcommerceCartItems");

            entity.HasKey(i => i.Id);

            entity.Property(i => i.ProductName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(i => i.Barcode)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(i => i.UnitPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(i => i.Quantity)
                .HasColumnType("decimal(18,3)");

            entity.Property(i => i.TaxRate)
                .HasColumnType("decimal(18,4)");

            entity.Property(i => i.LineSubTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(i => i.LineTaxTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(i => i.LineTotal)
                .HasColumnType("decimal(18,2)");
        });

        modelBuilder.Entity<EcommerceOrder>(entity =>
        {
            entity.ToTable("EcommerceOrders");

            entity.HasKey(o => o.Id);

            entity.HasIndex(o => o.StoreId);

            entity.HasIndex(o => o.OrderToken)
                .IsUnique();

            entity.Property(o => o.CustomerName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(o => o.CustomerEmail)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(o => o.CustomerPhone)
                .HasMaxLength(50);

            entity.Property(o => o.ShippingAddressLine1)
                .HasMaxLength(200);

            entity.Property(o => o.ShippingAddressLine2)
                .HasMaxLength(200);

            entity.Property(o => o.City)
                .HasMaxLength(100);

            entity.Property(o => o.StateOrProvince)
                .HasMaxLength(100);

            entity.Property(o => o.PostalCode)
                .HasMaxLength(50);

            entity.Property(o => o.Notes)
                .HasMaxLength(1000);

            entity.Property(o => o.FulfillmentMethod)
                .HasConversion<int>();

            entity.Property(o => o.PaymentMethod)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(o => o.Status)
                .HasConversion<int>();

            entity.Property(o => o.PaymentStatus)
                .HasConversion<int>();

            entity.Property(o => o.AttentionReason)
                .HasConversion<int>()
                .HasDefaultValue(OrderAttentionReason.None)
                .HasSentinel(OrderAttentionReason.None);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(o => o.AttentionResolvedBy)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_EcommerceOrders_AttentionResolvedAfterRaised",
                "\"AttentionResolvedAt\" IS NULL OR \"AttentionResolvedAt\" >= \"AttentionRaisedAt\""));

            entity.HasIndex(o => new { o.StoreId, o.AttentionReason })
                .HasDatabaseName("IX_EcommerceOrders_StoreId_AttentionReason")
                .HasFilter("\"AttentionReason\" <> 0");

            entity.HasIndex(o => new { o.StoreId, o.CreatedAt })
                .HasDatabaseName("IX_EcommerceOrders_StoreId_CreatedAt_PendingCard")
                .HasFilter("\"Status\" = 1 AND \"PaymentMethod\" = 'Card'");

            entity.Property(o => o.SubTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(o => o.TaxTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(o => o.Total)
                .HasColumnType("decimal(18,2)");

            entity.Property(o => o.CreatedAt)
                .IsRequired();

            entity.Property(o => o.UpdatedAt)
                .IsRequired();

            entity.HasIndex(o => o.SourceCartId)
                .IsUnique();

            entity.HasMany(o => o.Items)
                .WithOne(i => i.Order)
                .HasForeignKey(i => i.EcommerceOrderId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(o => o.PaymentTransactions)
                .WithOne(t => t.Order)
                .HasForeignKey(t => t.EcommerceOrderId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderAttentionHistory>(entity =>
        {
            entity.ToTable("OrderAttentionHistory", t =>
            {
                t.HasCheckConstraint("CK_OrderAttentionHistory_Event", "\"Event\" IN (1, 2)");
                t.HasCheckConstraint("CK_OrderAttentionHistory_Reason", "\"Reason\" <> 0");
                t.HasCheckConstraint(
                    "CK_OrderAttentionHistory_ResolvedBy",
                    "(\"Event\" = 2) = (\"ResolvedBy\" IS NOT NULL)");
            });

            entity.HasKey(h => h.Id);
            entity.Property(h => h.Id).ValueGeneratedNever();
            entity.Property(h => h.Event).HasConversion<short>();
            entity.Property(h => h.Reason).HasConversion<int>();
            entity.Property(h => h.ProviderPaymentId).HasMaxLength(64);
            entity.Property(h => h.CreatedAt).IsRequired();

            entity.HasOne<EcommerceOrder>()
                .WithMany()
                .HasForeignKey(h => h.OrderId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(h => new { h.OrderId, h.CreatedAt })
                .HasDatabaseName("IX_OrderAttentionHistory_OrderId_CreatedAt");
        });

        modelBuilder.Entity<MerchantAgreementDocument>(entity =>
        {
            entity.ToTable("MerchantAgreementDocuments", t =>
            {
                t.HasCheckConstraint(
                    "CK_MerchantAgreementDocuments_DocumentType",
                    "\"DocumentType\" IN (1, 2)");
                t.HasCheckConstraint(
                    "CK_MerchantAgreementDocuments_Locale",
                    "\"Locale\" IN ('es-AR', 'en')");
            });
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).ValueGeneratedNever();
            entity.Property(d => d.DocumentType).HasConversion<short>();
            entity.Property(d => d.Version).IsRequired().HasMaxLength(MerchantAgreementDocument.VersionMaxLength);
            entity.Property(d => d.Locale).IsRequired().HasMaxLength(MerchantAgreementDocument.LocaleMaxLength);
            entity.Property(d => d.Sha256).IsRequired().HasMaxLength(MerchantAgreementDocument.Sha256HexLength).IsFixedLength();
            entity.Property(d => d.BodyText).IsRequired();
            entity.Property(d => d.PublishedAtUtc).IsRequired();
            entity.HasIndex(d => new { d.DocumentType, d.Version, d.Locale })
                .IsUnique()
                .HasDatabaseName("UQ_MerchantAgreementDocuments_Type_Version_Locale");
            entity.HasAlternateKey(d => new { d.DocumentType, d.Version, d.Locale, d.Sha256 })
                .HasName("UQ_MerchantAgreementDocuments_Type_Version_Locale_Sha256");
        });

        modelBuilder.Entity<MerchantAgreementAcceptance>(entity =>
        {
            entity.ToTable("MerchantAgreementAcceptances", t =>
            {
                t.HasCheckConstraint(
                    "CK_MerchantAgreementAcceptances_DocumentType",
                    "\"DocumentType\" IN (1, 2)");
                t.HasCheckConstraint(
                    "CK_MerchantAgreementAcceptances_Locale",
                    "\"Locale\" IN ('es-AR', 'en')");
            });

            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).ValueGeneratedNever();
            entity.Property(a => a.DocumentType).HasConversion<short>();
            entity.Property(a => a.DocumentVersion).IsRequired().HasMaxLength(MerchantAgreementAcceptance.DocumentVersionMaxLength);
            entity.Property(a => a.DocumentSha256).IsRequired().HasMaxLength(MerchantAgreementAcceptance.Sha256HexLength).IsFixedLength();
            entity.Property(a => a.Locale).IsRequired().HasMaxLength(MerchantAgreementAcceptance.LocaleMaxLength);
            entity.Property(a => a.AcceptedByRole).HasConversion<short>();
            entity.Property(a => a.CheckboxLabelVersion).IsRequired().HasMaxLength(MerchantAgreementAcceptance.CheckboxLabelVersionMaxLength);
            entity.Property(a => a.CheckboxStartedUnticked).IsRequired();
            entity.Property(a => a.AcceptedAtUtc).IsRequired();
            entity.Property(a => a.IpAddress).HasMaxLength(MerchantAgreementAcceptance.IpAddressMaxLength);
            entity.Property(a => a.UserAgent).HasMaxLength(MerchantAgreementAcceptance.UserAgentMaxLength);

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(a => a.StoreId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<MerchantAgreementDocument>()
                .WithMany()
                .HasForeignKey(a => new
                {
                    a.DocumentType,
                    Version = a.DocumentVersion,
                    a.Locale,
                    Sha256 = a.DocumentSha256,
                })
                .HasPrincipalKey(d => new
                {
                    d.DocumentType,
                    d.Version,
                    d.Locale,
                    d.Sha256,
                })
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_MerchantAgreementAcceptances_PublishedDocument");

            entity.HasIndex(a => new { a.StoreId, a.DocumentType, a.AcceptedAtUtc })
                .HasDatabaseName("IX_MerchantAgreementAcceptances_StoreId_DocumentType_AcceptedAtUtc");
        });

        modelBuilder.Entity<EcommerceOrderItem>(entity =>
        {
            entity.ToTable("EcommerceOrderItems", t => t.HasCheckConstraint(
                "CK_EcommerceOrderItems_QuantityRestored",
                "\"QuantityRestored\" >= 0 AND \"QuantityRestored\" <= \"Quantity\""));

            entity.HasKey(i => i.Id);

            entity.Property(i => i.ProductName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(i => i.Barcode)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(i => i.UnitPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(i => i.Quantity)
                .HasColumnType("decimal(18,3)");

            entity.Property(i => i.QuantityRestored)
                .HasColumnType("decimal(18,3)")
                .HasDefaultValue(0m)
                .ValueGeneratedNever();

            entity.Property(i => i.TaxRate)
                .HasColumnType("decimal(18,4)");

            entity.Property(i => i.LineSubTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(i => i.LineTaxTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(i => i.LineTotal)
                .HasColumnType("decimal(18,2)");
        });

        modelBuilder.Entity<PaymentTransaction>(entity =>
        {
            entity.ToTable("PaymentTransactions");

            entity.HasKey(t => t.Id);

            entity.HasIndex(t => t.StoreId)
                .HasDatabaseName("IX_PaymentTransactions_StoreId");
            entity.HasIndex(t => new { t.StoreId, t.EcommerceOrderId })
                .HasDatabaseName("IX_PaymentTransactions_StoreId_EcommerceOrderId");
            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(t => t.StoreId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(t => t.Provider)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(t => t.ProviderReference)
                .HasMaxLength(200);

            entity.Property(t => t.Amount)
                .HasColumnType("decimal(18,2)");

            entity.Property(t => t.Status)
                .HasConversion<int>();

            entity.Property(t => t.ProviderPaymentId);
            entity.Property(t => t.ProviderStatus);

            entity.Property(t => t.RefundedAmount)
                .HasColumnType("decimal(18,2)");

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_PaymentTransactions_RefundedAmount",
                "\"RefundedAmount\" IS NULL OR (\"RefundedAmount\" >= 0 AND \"RefundedAmount\" <= \"Amount\")"));

            entity.Property(t => t.CreatedAt)
                .IsRequired();
        });

        modelBuilder.Entity<Store>(entity =>
        {
            entity.HasKey(s => s.Id);

            entity.Property(s => s.Name)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(s => s.Address)
                .IsRequired()
                .HasMaxLength(500);

            entity.Property(s => s.Phone)
                .HasMaxLength(50);

            entity.Property(s => s.Email)
                .HasMaxLength(200);

            entity.Property(s => s.Hours)
                .HasMaxLength(1000);

            entity.Property(s => s.LogoUrl)
                .HasMaxLength(500);

            entity.Property(s => s.FooterMessage)
                .HasMaxLength(500);

            entity.Property(s => s.Cuit)
                .HasMaxLength(11);

            entity.Property(s => s.LegalName)
                .HasMaxLength(200);

            entity.Property(s => s.IvaCondition)
                .HasConversion<string>()
                .HasMaxLength(30);

            entity.Property(s => s.GrossIncomeNumber)
                .HasMaxLength(50);

            entity.Property(s => s.ReceptorConditionKey)
                .HasMaxLength(30);

            entity.Property(s => s.ReceptorDocNro)
                .HasMaxLength(11);

            entity.Property(s => s.ReceptorName)
                .HasMaxLength(200);

            entity.Property(s => s.Subdomain)
                .IsRequired()
                .HasMaxLength(100);

            entity.HasIndex(s => s.Subdomain)
                .IsUnique();

            entity.Property(s => s.IsActive)
                .HasDefaultValue(true);

            entity.Property(s => s.LegalHold)
                .HasDefaultValue(false);
            entity.Property(s => s.LegalHoldReasonCode)
                .HasConversion<int?>();
            entity.Property(s => s.LegalHoldSetBy);
            entity.Property(s => s.LegalHoldSetAt);
            entity.Property(s => s.LegalHoldClearedBy);
            entity.Property(s => s.LegalHoldClearedAt);
            entity.Property(s => s.LegalHoldClearReason).HasMaxLength(128);

            entity.HasIndex(s => s.LegalHold)
                .HasFilter("\"LegalHold\" = TRUE")
                .HasDatabaseName("IX_Stores_LegalHold");

            entity.Property(s => s.CreatedAt)
                .IsRequired();

            entity.Property(s => s.UpdatedAt)
                .IsRequired();
        });

        modelBuilder.Entity<StoreProduct>(entity =>
        {
            entity.HasKey(sp => sp.Id);

            entity.Property(sp => sp.AddedAt)
                .IsRequired();

            entity.Property(sp => sp.IsActive)
                .HasDefaultValue(true);

            entity.HasIndex(sp => new { sp.StoreId, sp.ProductId })
                .IsUnique();

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(sp => sp.StoreId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(sp => sp.Product)
                .WithMany(p => p.StoreProducts)
                .HasForeignKey(sp => sp.ProductId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StoreInventory>(entity =>
        {
            entity.HasKey(si => si.Id);

            entity.Property(si => si.UpdatedAt)
                .IsRequired();

            entity.Property(si => si.Stock)
                .HasColumnType("decimal(18,3)");

            entity.Property(si => si.MinStock)
                .HasDefaultValue(10);

            entity.Property(si => si.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();

            entity.HasIndex(si => new { si.StoreId, si.ProductId })
                .IsUnique();

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(si => si.StoreId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Product>()
                .WithMany()
                .HasForeignKey(si => si.ProductId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StoreCustomer>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FullName).IsRequired().HasMaxLength(StoreCustomer.FullNameMaxLength);
            entity.Property(x => x.DocumentNumber).HasMaxLength(StoreCustomer.DocumentMaxLength);
            entity.Property(x => x.Email).HasMaxLength(StoreCustomer.EmailMaxLength);
            entity.Property(x => x.Phone).HasMaxLength(StoreCustomer.PhoneMaxLength);
            entity.Property(x => x.Notes).HasMaxLength(StoreCustomer.NotesMaxLength);
            entity.HasIndex(x => new { x.StoreId, x.FullName });
            entity.HasIndex(x => new { x.StoreId, x.Email }).IsUnique().HasFilter("\"Email\" IS NOT NULL");
            entity.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StoreSettings>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.Property(x => x.RequireIndependentApprover)
                .IsRequired();

            entity.Property(x => x.DeliveryEnabled)
                .IsRequired()
                .HasDefaultValue(true);

            entity.Property(x => x.CreatedAt)
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .IsRequired();

            entity.Property(x => x.Timezone)
                .IsRequired(false)
                .HasMaxLength(64);

            entity.Property(x => x.Version)
                .IsRowVersion();

            entity.Property(x => x.MercadoPagoEnabled)
                .IsRequired(false);

            entity.Property(x => x.MercadoPagoAccessTokenEncrypted)
                .IsRequired(false)
                .HasMaxLength(2000);

            entity.Property(x => x.MercadoPagoPublicKey)
                .IsRequired(false)
                .HasMaxLength(500);

            entity.Property(x => x.MercadoPagoWebhookSecretEncrypted)
                .IsRequired(false)
                .HasMaxLength(2000);

            entity.Property(x => x.MercadoPagoMode)
                .IsRequired(false)
                .HasMaxLength(20);

            entity.Property(x => x.MercadoPagoCollectorId)
                .IsRequired(false)
                .HasMaxLength(100);

            entity.Property(x => x.MercadoPagoUserId)
                .IsRequired(false)
                .HasMaxLength(100);

            entity.HasIndex(x => x.MercadoPagoUserId)
                .IsUnique()
                .HasDatabaseName(global::ArggonStores.Domain.Entities.StoreSettings.MercadoPagoUserIdUniqueIndexName)
                .HasFilter("\"MercadoPagoUserId\" IS NOT NULL");

            entity.Property(x => x.MercadoPagoRefreshTokenEncrypted)
                .IsRequired(false)
                .HasMaxLength(2000);

            entity.Property(x => x.MercadoPagoSellerEmail)
                .IsRequired(false)
                .HasMaxLength(320);

            entity.Property(x => x.MercadoPagoUpdatedAt)
                .IsRequired(false);

            entity.Property(x => x.MercadoPagoAuthorizedAt)
                .IsRequired(false);

            entity.Property(x => x.FederationInstanceId)
                .IsRequired(false);

            entity.Property(x => x.FederationApiKeyEncrypted)
                .IsRequired(false)
                .HasMaxLength(2000);

            entity.Property(x => x.FederationPublicStorefrontUrl)
                .IsRequired(false)
                .HasMaxLength(500);

            entity.Property(x => x.FederationLastSyncedAtUtc)
                .IsRequired(false);

            entity.Property(x => x.FederationLastError)
                .IsRequired(false)
                .HasMaxLength(500);

            entity.HasIndex(x => x.StoreId)
                .IsUnique();

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(x => x.StoreId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StoreProductPrice>(entity =>
        {
            entity.HasKey(sp => sp.Id);

            entity.Property(sp => sp.Price)
                .HasColumnType("decimal(18,2)");

            entity.Property(sp => sp.UpdatedAt)
                .IsRequired();

            entity.HasIndex(sp => new { sp.StoreId, sp.ProductId })
                .IsUnique();

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(sp => sp.StoreId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Product>()
                .WithMany()
                .HasForeignKey(sp => sp.ProductId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProductPriceHistory>(entity =>
        {
            entity.HasKey(pph => pph.Id);

            entity.Property(pph => pph.Price)
                .HasColumnType("decimal(18,2)");

            entity.Property(pph => pph.ChangedAt)
                .IsRequired();

            entity.HasIndex(pph => new { pph.ProductId, pph.StoreId });

            entity.HasIndex(pph => pph.ChangedAt)
                .IsDescending(true);

            entity.HasOne<Product>()
                .WithMany()
                .HasForeignKey(pph => pph.ProductId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Store>()
                .WithMany()
                .HasForeignKey(pph => pph.StoreId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(pph => pph.ChangedByUserId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CashShift>(entity =>
        {
            entity.HasKey(cs => cs.Id);
            entity.Property<uint>("xmin").IsRowVersion();

            entity.Property(cs => cs.OpeningBalance)
                .HasColumnType("decimal(18,2)");

            entity.Property(cs => cs.ClosingBalance)
                .HasColumnType("decimal(18,2)");

            entity.Property(cs => cs.ExpectedBalance)
                .HasColumnType("decimal(18,2)");

            entity.Property(cs => cs.Difference)
                .HasColumnType("decimal(18,2)");

            entity.Property(cs => cs.Status)
                .HasConversion<int>();

            entity.Property(cs => cs.ReconciliationStatus)
                .HasConversion<int>();

            entity.Property(cs => cs.AdjustmentNote)
                .HasMaxLength(500);

            entity.Property(cs => cs.Notes)
                .HasMaxLength(500);

            entity.HasIndex(cs => cs.StoreId);
            entity.HasIndex(cs => cs.CashierId);
            entity.HasIndex(cs => cs.Status);
            entity.HasIndex(cs => new { cs.StoreId, cs.CashierId, cs.Status });
            entity.HasIndex(cs => new { cs.CashierId, cs.StoreId })
                .IsUnique()
                .HasFilter("\"Status\" = 0");

            entity.HasOne(cs => cs.Store)
                .WithMany()
                .HasForeignKey(cs => cs.StoreId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(cs => cs.Cashier)
                .WithMany()
                .HasForeignKey(cs => cs.CashierId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(cs => cs.Transactions)
                .WithOne(t => t.CashShift)
                .HasForeignKey(t => t.CashShiftId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CashTransaction>(entity =>
        {
            entity.HasKey(ct => ct.Id);

            entity.Property(ct => ct.Amount)
                .HasColumnType("decimal(18,2)");

            entity.Property(ct => ct.Type)
                .HasConversion<int>();

            entity.Property(ct => ct.ReferenceType)
                .HasMaxLength(50);

            entity.Property(ct => ct.Notes)
                .HasMaxLength(500);

            entity.HasIndex(ct => ct.CashShiftId);
            entity.HasIndex(ct => new { ct.ReferenceType, ct.ReferenceId });
        });

        modelBuilder.Entity<WebhookEvent>(entity =>
        {
            entity.ToTable("WebhookEvents");

            entity.HasKey(we => we.Id);

            entity.Property(we => we.Provider)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(we => we.ProviderReference)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(we => we.RawPayload)
                .IsRequired();

            entity.Property(we => we.Status)
                .HasConversion<int>();

            entity.Property(we => we.LastError)
                .IsRequired(false);

            entity.Ignore(we => we.ClaimedLeaseUntil);
            entity.Ignore(we => we.ProviderStateChanged);

            entity.Property(we => we.LastProviderState)
                .HasMaxLength(200);

            entity.HasIndex(we => new { we.Provider, we.StoreId, we.ProviderReference })
                .IsUnique();

            entity.HasIndex(we => new { we.Provider, we.ProviderReference })
                .IsUnique()
                .HasFilter("\"StoreId\" IS NULL")
                .HasDatabaseName("UQ_WebhookEvents_Provider_ProviderReference_PlatformNullStore");

            entity.HasIndex(we => new { we.StoreId, we.NextRetryAt })
                .HasFilter("\"Status\" = 0");
        });

        modelBuilder.ApplyConfiguration(new SubscriptionPlanConfiguration());
        modelBuilder.ApplyConfiguration(new StoreSubscriptionConfiguration());
        modelBuilder.ApplyConfiguration(new StoreSubscriptionEventConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionInvoiceHookConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionChargeConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionCancellationRequestConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionConstanciaConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionChargeRefundAttemptConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionConstanciaDeliveryConfiguration());
        modelBuilder.ApplyConfiguration(new EmailSendRecordConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformFiscalIssuerConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformSubscriptionInvoiceConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformSubscriptionCreditNoteConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformSubscriptionInvoiceAttemptConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformSubscriptionCreditNoteAttemptConfiguration());

        modelBuilder.ApplyConfiguration(new StoreOperationalPurgeStateConfiguration());
        modelBuilder.ApplyConfiguration(new FiscalArchiveBillingChargeConfiguration());
        modelBuilder.ApplyConfiguration(new FiscalArchiveBillingEventConfiguration());
        modelBuilder.ApplyConfiguration(new FiscalArchiveMpPaymentConfiguration());
        modelBuilder.ApplyConfiguration(new StoreLegalHoldEventConfiguration());
        modelBuilder.ApplyConfiguration(new OperationalPurgeStepAuditConfiguration());
        modelBuilder.ApplyConfiguration(new OperationalPurgeAuthorizationConfiguration());
        modelBuilder.ApplyConfiguration(new PlatformAuditConfiguration());
        modelBuilder.ApplyConfiguration(new MonotributoTripwireAuditConfiguration());
        modelBuilder.ApplyConfiguration(new FederatedStoreConfiguration());
        modelBuilder.ApplyConfiguration(new FederatedCatalogItemConfiguration());

        ApplyTenantQueryFilters(modelBuilder);
    }

    private void ApplyTenantQueryFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (entityType.ClrType is not { } clr || !typeof(ITenantScoped).IsAssignableFrom(clr))
            {
                continue;
            }

            typeof(PosDbContext)
                .GetMethod(nameof(SetTenantQueryFilter), BindingFlags.Instance | BindingFlags.NonPublic)!
                .MakeGenericMethod(clr)
                .Invoke(this, [modelBuilder]);
        }
    }

    private void SetTenantQueryFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantScoped
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(e =>
            TenantFilterBypass || e.StoreId == TenantFilterStoreId);
    }
}
