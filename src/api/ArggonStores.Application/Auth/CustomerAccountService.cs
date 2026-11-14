using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Application.Payments;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ErrorOr;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Auth;

public class CustomerAccountService : ICustomerAccountService
{
    public const int MaxFailedAccessCount = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    // Token lifetime of the (retired) self-service password-reset flow, kept as part of
    // the token infra for the future comeback once an email/notification layer exists
    // (task-password-reset-tokens-are-never-delivered-no-email-layer).
    public static readonly TimeSpan PasswordResetTokenLifetime = TimeSpan.FromMinutes(15);

    private const string GenericInvalidCredentialsError = "Invalid email or password.";
    private const string AccountLockedError = "This account is temporarily locked. Please try again later.";

    private static readonly System.Text.RegularExpressions.Regex EmailRegex =
        new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    // Precomputed bcrypt hash of a fixed dummy password. Verifying against it when the
    // email is unknown keeps the response time symmetric with the known-email path, so
    // login timing cannot be used to enumerate registered emails (security H2).
    private const string DummyPasswordHash = "$2a$12$/b7Atg1nrsMcV.Bixj1oUe6I5FjViH9OPmadHabGqcQONUExo4Oym";

    private readonly ICustomerRepository _customerRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly ICartRepository _cartRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenGenerator _tokenGenerator;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPaymentService _paymentService;
    private readonly ITenantContext _tenantContext;
    private readonly ILogger<CustomerAccountService> _logger;

    public CustomerAccountService(
        ICustomerRepository customerRepository,
        IOrderRepository orderRepository,
        IStoreRepository storeRepository,
        ICartRepository cartRepository,
        IPasswordHasher passwordHasher,
        ITokenGenerator tokenGenerator,
        IRefreshTokenService refreshTokenService,
        IUnitOfWork unitOfWork,
        IPaymentService paymentService,
        ITenantContext tenantContext,
        ILogger<CustomerAccountService> logger)
    {
        _customerRepository = customerRepository;
        _orderRepository = orderRepository;
        _storeRepository = storeRepository;
        _cartRepository = cartRepository;
        _passwordHasher = passwordHasher;
        _tokenGenerator = tokenGenerator;
        _refreshTokenService = refreshTokenService;
        _unitOfWork = unitOfWork;
        _paymentService = paymentService;
        _tenantContext = tenantContext;
        _logger = logger;
    }

    public async Task<ErrorOr<CustomerAuthResult>> RegisterAsync(CustomerRegisterRequest request, string? deviceFingerprint = null, CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var fullName = request.FullName?.Trim() ?? string.Empty;

        if (email.Length == 0 || !EmailRegex.IsMatch(email))
            return Error.Validation("Customer.Email", "A valid email address is required.");

        if (string.IsNullOrWhiteSpace(request.Password) || !IsPasswordStrongEnough(request.Password))
            return Error.Validation("Customer.Password", "Password must be at least 8 characters long and contain at least one letter and one digit.");

        if (fullName.Length == 0)
            return Error.Validation("Customer.FullName", "Full name is required.");

        var existing = await _customerRepository.GetByEmailAsync(email, cancellationToken);
        if (existing is not null)
            // Deliberate trade-off (spec customer-session): a 409 here is allowed and
            // accepted — registration inherently reveals existing emails, and the
            // password-reset/login paths are the enumeration-hardened surfaces.
            return Error.Conflict("Customer.Email", "An account with this email already exists.");

        var customer = new Customer(
            Guid.NewGuid(),
            email,
            _passwordHasher.Hash(request.Password),
            fullName,
            string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim());

        await _customerRepository.AddAsync(customer, cancellationToken);

        // #1045/#1053: do NOT auto-claim guest orders by email at register. Matching
        // CustomerEmail alone is not proof of ownership (no email verification). The
        // verified-email claim flow is tracked separately; leave orders unclaimed here.

        var response = await IssueSessionAsync(customer, deviceFingerprint, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return response;
    }

    public async Task<ErrorOr<CustomerAuthResult>> LoginAsync(CustomerLoginRequest request, string? deviceFingerprint = null, CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var now = DateTime.UtcNow;

        var customer = await _customerRepository.GetByEmailAsync(email, cancellationToken);

        if (customer is null || !customer.IsActive)
        {
            // Symmetric dummy verification so timing does not reveal whether the email
            // exists (security H2). Note: the inactive-account branch shares the same
            // generic error on purpose — no extra work is done there because the
            // lockout/credential path is not taken for inactive accounts.
            if (customer is null)
                _passwordHasher.Verify(request.Password, DummyPasswordHash);

            return Error.Failure("Customer.InvalidCredentials", GenericInvalidCredentialsError);
        }

        // A locked account is rejected before any credential check (design D2 — Identity-style lockout).
        if (customer.IsLockedOut(now))
            return Error.Failure("Customer.LockedOut", AccountLockedError);

        if (!_passwordHasher.Verify(request.Password, customer.PasswordHash))
        {
            customer.RecordFailedAccess(now, MaxFailedAccessCount, LockoutDuration);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Error.Failure("Customer.InvalidCredentials", GenericInvalidCredentialsError);
        }

        customer.RecordSuccessfulLogin();

        var response = await IssueSessionAsync(customer, deviceFingerprint, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return response;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return;

        await _refreshTokenService.RevokeFamilyAsync(refreshToken, cancellationToken);
    }

    public async Task<ErrorOr<CustomerDto>> GetProfileAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetByIdAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        return ToDto(customer);
    }

    public async Task<ErrorOr<CustomerDto>> UpdateProfileAsync(Guid customerId, CustomerProfileUpdateRequest request, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetByIdAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        try
        {
            customer.UpdateProfile(request.FullName, request.Phone);
        }
        catch (DomainValidationException ex)
        {
            return Error.Validation("Customer.FullName", ex.Message);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(customer);
    }

    /// <summary>
    /// Authenticated password change: the current password is verified first, and only
    /// the OTHER refresh families are revoked — the session that performed the change
    /// (identified by its raw refresh cookie token) survives.
    /// </summary>
    public async Task<ErrorOr<Success>> ChangePasswordAsync(Guid customerId, CustomerChangePasswordRequest request, string? currentRefreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.CurrentPassword))
            return Error.Validation("Customer.CurrentPassword", "The current password is required.");

        if (string.IsNullOrWhiteSpace(request.NewPassword) || !IsPasswordStrongEnough(request.NewPassword))
            return Error.Validation("Customer.Password", "Password must be at least 8 characters long and contain at least one letter and one digit.");

        var customer = await _customerRepository.GetByIdAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        if (!_passwordHasher.Verify(request.CurrentPassword, customer.PasswordHash))
            return Error.Validation("Customer.CurrentPassword", "The current password is incorrect.");

        customer.SetPassword(_passwordHasher.Hash(request.NewPassword));

        // Spec: other sessions are signed out — every refresh family except the
        // initiating one is revoked.
        await _refreshTokenService.RevokeAllForCustomerExceptFamilyAsync(customer.Id, currentRefreshToken ?? string.Empty, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success;
    }

    // ── Address book (design D2) ──
    //
    // The methods below are the SINGLE HOME of the address-book invariants:
    //   * at most one default address (unique filtered index enforces it at the DB), and
    //   * the first saved address is always the default (an address book must not stay
    //     headless).
    // They cannot live on the Customer aggregate because the unique index forces a
    // two-phase save (clear the old default → persist → write the new one) — EF applies
    // inserts before updates within a single SaveChanges, so a single atomic aggregate
    // mutation would violate the index.

    /// <summary>Upper bound on saved addresses per customer (cheap abuse guard).</summary>
    public const int MaxSavedAddresses = 20;

    public async Task<ErrorOr<IReadOnlyList<CustomerAddressDto>>> GetAddressesAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        // Default first, then most recently created (Guid v7/random: stable enough by id).
        var addresses = customer.Addresses
            .OrderByDescending(a => a.IsDefault)
            .ThenBy(a => a.Id)
            .Select(ToDto)
            .ToList();

        return addresses;
    }

    public async Task<ErrorOr<CustomerAddressDto>> CreateAddressAsync(Guid customerId, CustomerAddressRequest request, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        if (customer.Addresses.Count >= MaxSavedAddresses)
            return Error.Validation(
                "CustomerAddress.Limit",
                $"No se pueden guardar más de {MaxSavedAddresses} direcciones.");

        // The first saved address always becomes the default (see invariants above).
        var isDefault = request.IsDefault || customer.Addresses.Count == 0;

        try
        {
            // Atomicity: the two-phase save below (required by the unique filtered index
            // on the default address) must not leave the book headless if it fails after
            // the intermediate save — the whole switch runs in a single DB transaction
            // via the unit of work.
            var address = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // Phase 1: clear + persist the old default BEFORE inserting the new
                // default row (EF applies inserts before updates in one SaveChanges).
                if (isDefault && customer.Addresses.Any(a => a.IsDefault))
                {
                    foreach (var existing in customer.Addresses.Where(a => a.IsDefault))
                    {
                        existing.SetDefault(false);
                    }

                    await _unitOfWork.SaveChangesAsync(ct);
                }

                var created = new CustomerAddress(
                    Guid.NewGuid(),
                    customer.Id,
                    request.Label?.Trim() ?? string.Empty,
                    request.Line1?.Trim() ?? string.Empty,
                    string.IsNullOrWhiteSpace(request.Line2) ? null : request.Line2.Trim(),
                    request.City?.Trim() ?? string.Empty,
                    request.StateOrProvince?.Trim() ?? string.Empty,
                    string.IsNullOrWhiteSpace(request.PostalCode) ? null : request.PostalCode.Trim(),
                    isDefault);

                // Explicit Add through the repository: the address has a client-generated
                // key, so attaching via the navigation collection would track it as Modified.
                await _customerRepository.AddAddressAsync(created, ct);
                await _unitOfWork.SaveChangesAsync(ct);
                return created;
            }, cancellationToken);

            return ToDto(address);
        }
        catch (DomainValidationException ex)
        {
            return Error.Validation("CustomerAddress.Invalid", ex.Message);
        }
    }

    public async Task<ErrorOr<CustomerAddressDto>> UpdateAddressAsync(Guid customerId, Guid addressId, CustomerAddressRequest request, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        var address = customer.Addresses.FirstOrDefault(a => a.Id == addressId);
        if (address is null)
            return Error.NotFound("CustomerAddress.NotFound", "Address not found.");

        try
        {
            // Atomicity: same single-transaction two-phase save as CreateAddressAsync —
            // a failure after the intermediate save must not leave the book headless.
            var updated = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                address.Update(
                    request.Label?.Trim() ?? string.Empty,
                    request.Line1?.Trim() ?? string.Empty,
                    string.IsNullOrWhiteSpace(request.Line2) ? null : request.Line2.Trim(),
                    request.City?.Trim() ?? string.Empty,
                    request.StateOrProvince?.Trim() ?? string.Empty,
                    string.IsNullOrWhiteSpace(request.PostalCode) ? null : request.PostalCode.Trim());

                if (request.IsDefault && !address.IsDefault)
                {
                    // Phase 1: clear + persist the old default first (unique index on the
                    // default address; EF applies inserts before updates in one save).
                    foreach (var existing in customer.Addresses.Where(a => a.IsDefault))
                    {
                        existing.SetDefault(false);
                    }

                    await _unitOfWork.SaveChangesAsync(ct);

                    // Phase 2: promote this address.
                    address.SetDefault(true);
                }

                await _unitOfWork.SaveChangesAsync(ct);
                return address;
            }, cancellationToken);

            return ToDto(updated);
        }
        catch (DomainValidationException ex)
        {
            return Error.Validation("CustomerAddress.Invalid", ex.Message);
        }
    }

    public async Task<ErrorOr<Success>> DeleteAddressAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        var address = customer.Addresses.FirstOrDefault(a => a.Id == addressId);
        if (address is null)
            return Error.NotFound("CustomerAddress.NotFound", "Address not found.");

        customer.Addresses.Remove(address);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success;
    }

    public async Task<ErrorOr<CustomerAddressDto>> SetDefaultAddressAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        var address = customer.Addresses.FirstOrDefault(a => a.Id == addressId);
        if (address is null)
            return Error.NotFound("CustomerAddress.NotFound", "Address not found.");

        // Same single-transaction two-phase save as CreateAddressAsync (unique index on
        // the default address; atomic so the book can never be left headless).
        var updated = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var existing in customer.Addresses.Where(a => a.IsDefault))
            {
                existing.SetDefault(false);
            }

            await _unitOfWork.SaveChangesAsync(ct);
            address.SetDefault(true);

            await _unitOfWork.SaveChangesAsync(ct);
            return address;
        }, cancellationToken);

        return ToDto(updated);
    }

    // ── Cross-store order history (design D4) ──

    public async Task<ErrorOr<PaginatedResponse<CustomerOrderDto>>> GetOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetByIdAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Customer JWTs carry no StoreId — list is cross-store by CustomerId only.
        List<EcommerceOrder> items;
        int totalCount;
        using (_tenantContext.RunAsPlatform("customer-orders-list"))
        {
            (items, totalCount) = await _orderRepository.GetByCustomerPaginatedAsync(customerId, page, pageSize, cancellationToken);
        }

        // Resolve the store identity for the page's distinct stores (bounded by pageSize,
        // so per-id lookups stay small and avoid a Store navigation on EcommerceOrder).
        // Store is not ITenantScoped.
        var storeIds = items.Select(o => o.StoreId).Distinct().ToList();
        var storesById = new Dictionary<Guid, Store>();
        foreach (var storeId in storeIds)
        {
            var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
            if (store is not null)
            {
                storesById[storeId] = store;
            }
        }

        return new PaginatedResponse<CustomerOrderDto>
        {
            Items = items.Select(o => ToDto(o, storesById)).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ErrorOr<CustomerOrderDetailDto>> GetOrderDetailAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default)
    {
        // Ownership is CustomerId (never trust a client-supplied store). Cross-store read.
        EcommerceOrder? order;
        using (_tenantContext.RunAsPlatform("customer-order-detail"))
        {
            order = await _orderRepository.GetByCustomerAndIdAsync(customerId, orderId, cancellationToken);
        }

        if (order is null)
            return Error.NotFound("Order.NotFound", "Order not found.");

        var store = await _storeRepository.GetByIdAsync(order.StoreId, cancellationToken);
        // #1041 + S2: PaymentTransaction store scope joins EcommerceOrders — need RunAs.
        bool paymentInReview;
        using (_tenantContext.RunAs(order.StoreId, "customer-order-detail-payment-review"))
        {
            paymentInReview = await _paymentService.HasPaymentInReviewAsync(
                order.Id, order.StoreId, cancellationToken);
        }

        return ToDetailDto(order, store) with
        {
            PaymentInReview = paymentInReview
        };
    }

    public async Task<ErrorOr<PaymentPreferenceResponse>> CreateOrderPaymentPreferenceAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default)
    {
        // Resolve under platform filtered by CustomerId; write preference under the order's store.
        EcommerceOrder? order;
        using (_tenantContext.RunAsPlatform("customer-order-pay-now-resolve"))
        {
            order = await _orderRepository.GetByCustomerAndIdAsync(customerId, orderId, cancellationToken);
        }

        if (order is null)
            return Error.NotFound("Order.NotFound", "Order not found.");

        // Review P1 (task-order-detail-pay-now-from-my-orders): only an order still
        // awaiting payment is payable. PaymentService refuses cash and paid
        // transactions, but a Cancelled order keeps PaymentStatus == Pending with no
        // paid transaction — it would open a preference the webhook can never
        // reconcile (ApplyPaymentStatus throws for Cancelled). The storefront's
        // abandoned-payment retry is still PendingPayment, so this is exactly the
        // payable set. Fulfilled/Paid statuses fall here too, before PaymentService.
        // #885: a rejected/cancelled MP payment leaves the order Failed; PaymentService
        // decides whether that retry is still inside its window.
        if (order.Status is not (EcommerceOrderStatus.PendingPayment or EcommerceOrderStatus.Failed))
            return Error.Validation("Order.PaymentPreference", "Este pedido ya no se puede pagar en línea.");

        try
        {
            // IPaymentService owns the payment rules server-side: cash orders and
            // already-paid orders never open a preference, and the gateway call +
            // transaction row are the single source for the storefront flow too.
            // #892: the preference returns the shopper to this order's account page
            // (back_urls built from configuration only; see MercadoPagoGateway).
            // StoreSettings / MP credentials are ITenantScoped — RunAs the order's store.
            using (_tenantContext.RunAs(order.StoreId, "customer-order-pay-now"))
            {
                var (initPoint, preferenceId) = await _paymentService.CreateAccountPaymentPreferenceAsync(order.Id, order, cancellationToken);
                return new PaymentPreferenceResponse
                {
                    InitPoint = initPoint,
                    PreferenceId = preferenceId,
                    // PublicKey serves the embedded-checkout flow only; the account
                    // detail page navigates to InitPoint, so it stays empty here.
                    PublicKey = string.Empty
                };
            }
        }
        catch (DomainValidationException ex)
        {
            // User-appropriate rule messages (cash pickup copy) travel as-is;
            // everything else collapses to one generic line (task-issue-40).
            return Error.Validation("Order.PaymentPreference", ex.Message);
        }
        catch (InvalidOperationException)
        {
            return Error.Validation("Order.PaymentPreference", "No se pudo iniciar el pago de este pedido.");
        }
    }

    private static CustomerOrderDetailDto ToDetailDto(EcommerceOrder order, Store? store)
    {
        return new CustomerOrderDetailDto
        {
            Id = order.Id,
            StoreId = order.StoreId,
            StoreName = store?.Name ?? string.Empty,
            StoreSubdomain = store?.Subdomain ?? string.Empty,
            Status = order.Status.ToString(),
            PaymentStatus = order.PaymentStatus.ToString(),
            PaymentMethod = order.PaymentMethod.ToString(),
            FulfillmentMethod = order.FulfillmentMethod.ToString(),
            ShippingAddressLine1 = order.ShippingAddressLine1,
            ShippingAddressLine2 = order.ShippingAddressLine2,
            City = order.City,
            StateOrProvince = order.StateOrProvince,
            PostalCode = order.PostalCode,
            SubTotal = order.SubTotal,
            TaxTotal = order.TaxTotal,
            Total = order.Total,
            CreatedAt = order.CreatedAt,
            PaidAt = order.PaidAt,
            Items = order.Items
                .OrderBy(i => i.ProductName)
                .Select(i => new EcommerceOrderItemDto
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    TaxRate = i.TaxRate,
                    LineSubTotal = i.LineSubTotal,
                    LineTaxTotal = i.LineTaxTotal,
                    LineTotal = i.LineTotal
                })
                .ToList()
        };
    }

    private static CustomerAddressDto ToDto(CustomerAddress address)
    {
        return new CustomerAddressDto
        {
            Id = address.Id,
            Label = address.Label,
            Line1 = address.Line1,
            Line2 = address.Line2,
            City = address.City,
            StateOrProvince = address.StateOrProvince,
            PostalCode = address.PostalCode,
            IsDefault = address.IsDefault
        };
    }

    private static CustomerOrderDto ToDto(EcommerceOrder order, IReadOnlyDictionary<Guid, Store> storesById)
    {
        var store = storesById.TryGetValue(order.StoreId, out var resolved)
            ? resolved
            : null;

        return new CustomerOrderDto
        {
            Id = order.Id,
            StoreId = order.StoreId,
            StoreName = store?.Name ?? string.Empty,
            StoreSubdomain = store?.Subdomain ?? string.Empty,
            Status = order.Status.ToString(),
            PaymentStatus = order.PaymentStatus.ToString(),
            Total = order.Total,
            CreatedAt = order.CreatedAt
        };
    }

    private async Task<CustomerAuthResult> IssueSessionAsync(Customer customer, string? deviceFingerprint, CancellationToken cancellationToken)
    {
        var issued = await _refreshTokenService.IssueCustomerRefreshTokenAsync(customer.Id, deviceFingerprint, cancellationToken);

        return new CustomerAuthResult
        {
            AccessToken = _tokenGenerator.GenerateCustomerAccessToken(customer.Id, customer.Email, customer.FullName),
            RawRefreshToken = issued.RawToken,
            Customer = ToDto(customer)
        };
    }

    private static CustomerDto ToDto(Customer customer)
    {
        return new CustomerDto
        {
            Id = customer.Id,
            Email = customer.Email,
            FullName = customer.FullName,
            Phone = customer.Phone
        };
    }

    private static string NormalizeEmail(string? email)
    {
        return (email ?? string.Empty).Trim().ToLowerInvariant();
    }

    private static bool IsPasswordStrongEnough(string password)
    {
        return password.Length >= 8
            && password.Any(char.IsLetter)
            && password.Any(char.IsDigit);
    }

    // ── Data-subject rights (Ley 25.326 arts. 14-16, #742) ──

    public async Task<ErrorOr<CustomerDataExportDto>> ExportDataAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        // Cross-store read: customer JWTs carry no StoreId (same platform scope as the
        // cross-store order history list).
        List<EcommerceOrder> orders;
        using (_tenantContext.RunAsPlatform("customer-data-export"))
        {
            orders = await _orderRepository.GetByCustomerForExportAsync(customerId, cancellationToken);
        }

        var storesById = new Dictionary<Guid, Store>();
        foreach (var storeId in orders.Select(o => o.StoreId).Distinct())
        {
            var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
            if (store is not null)
            {
                storesById[storeId] = store;
            }
        }

        return new CustomerDataExportDto
        {
            GeneratedAt = DateTime.UtcNow,
            Account = new CustomerDataExportAccountDto
            {
                Id = customer.Id,
                FullName = customer.FullName,
                Email = customer.Email,
                Phone = customer.Phone,
                CreatedAt = customer.CreatedAt
            },
            Addresses = customer.Addresses
                .OrderByDescending(a => a.IsDefault)
                .ThenBy(a => a.Label)
                .Select(a => new CustomerDataExportAddressDto
                {
                    Label = a.Label,
                    Line1 = a.Line1,
                    Line2 = a.Line2,
                    City = a.City,
                    StateOrProvince = a.StateOrProvince,
                    PostalCode = a.PostalCode,
                    IsDefault = a.IsDefault
                })
                .ToList(),
            Orders = orders.Select(o => new CustomerDataExportOrderDto
            {
                OrderId = o.Id,
                StoreName = storesById.TryGetValue(o.StoreId, out var store) ? store.Name : string.Empty,
                Status = o.Status.ToString(),
                PaymentStatus = o.PaymentStatus.ToString(),
                PaymentMethod = o.PaymentMethod.ToString(),
                FulfillmentMethod = o.FulfillmentMethod.ToString(),
                SubTotal = o.SubTotal,
                TaxTotal = o.TaxTotal,
                Total = o.Total,
                CreatedAt = o.CreatedAt,
                PaidAt = o.PaidAt,
                ShippingAddressLine1 = o.ShippingAddressLine1,
                ShippingAddressLine2 = o.ShippingAddressLine2,
                City = o.City,
                StateOrProvince = o.StateOrProvince,
                PostalCode = o.PostalCode,
                Notes = o.Notes,
                Items = o.Items.Select(i => new CustomerDataExportOrderItemDto
                {
                    ProductName = i.ProductName,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    LineTotal = i.LineTotal
                }).ToList()
            }).ToList()
        };
    }

    public async Task<ErrorOr<Success>> DeleteAccountAsync(Guid customerId, CustomerDeleteAccountRequest request, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        var password = request.Password ?? string.Empty;
        if (password.Length == 0 || !_passwordHasher.Verify(password, customer.PasswordHash))
            return Error.Validation("Customer.Password", "La contraseña actual es incorrecta.");

        var confirmation = (request.Confirmation ?? string.Empty).Trim();
        if (!string.Equals(confirmation, customer.Email, StringComparison.OrdinalIgnoreCase))
            return Error.Validation("Customer.Confirmation", "Escribí el email de la cuenta para confirmar la eliminación.");

        List<EcommerceOrder> orders;
        using (_tenantContext.RunAsPlatform("customer-account-delete"))
        {
            orders = await _orderRepository.GetByCustomerForAnonymizationAsync(customerId, cancellationToken);
        }

        // Suppression does not proceed while the account still has obligations in flight
        // (Ley 25.326 art. 16.5): the buyer cannot walk away from an unpaid/undelivered order.
        if (orders.Any(o => o.Status is EcommerceOrderStatus.PendingPayment or EcommerceOrderStatus.Paid))
            return Error.Conflict("Customer.ActiveOrders", "Tenés pedidos en curso. Esperá a que se completen o se cancelen antes de eliminar la cuenta.");

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            customer.Anonymize();
            _customerRepository.Update(customer);

            foreach (var order in orders)
            {
                order.AnonymizeCustomerData();
            }

            await _customerRepository.RemoveAddressesAsync(customerId, ct);

            using (_tenantContext.RunAsPlatform("customer-account-delete"))
            {
                await _cartRepository.AnonymizeCustomerCartsAsync(customerId, ct);
            }

            await _unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

        await _refreshTokenService.RevokeAllForCustomerAsync(customerId, cancellationToken);

        _logger.LogInformation("Customer account deleted and anonymized (CustomerId {CustomerId}).", customerId);
        return Result.Success;
    }
}
