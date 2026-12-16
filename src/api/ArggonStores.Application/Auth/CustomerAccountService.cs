using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Privacy;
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

    private const string GenericInvalidCredentialsError = "Invalid email or password.";
    private const string AccountLockedError = "This account is temporarily locked. Please try again later.";
    private const string GuestOrderNotFoundError = "No encontramos un pedido con esos datos.";
    private const string DeletedEmailDomainSuffix = "@deleted.arggonstores.invalid";

    private static readonly System.Text.RegularExpressions.Regex EmailRegex =
        new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private const string DummyPasswordHash = "$2a$12$/b7Atg1nrsMcV.Bixj1oUe6I5FjViH9OPmadHabGqcQONUExo4Oym";

    private readonly ICustomerRepository _customerRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly ICartRepository _cartRepository;
    private readonly IWithdrawalRequestRepository _withdrawalRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenGenerator _tokenGenerator;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPaymentService _paymentService;
    private readonly ITenantContext _tenantContext;
    private readonly IInternationalTransferConsentService _dataTransferConsent;
    private readonly IDataTransferConsentRepository _dataTransferConsents;
    private readonly ILogger<CustomerAccountService> _logger;

    public CustomerAccountService(
        ICustomerRepository customerRepository,
        IOrderRepository orderRepository,
        IStoreRepository storeRepository,
        ICartRepository cartRepository,
        IWithdrawalRequestRepository withdrawalRepository,
        IPasswordHasher passwordHasher,
        ITokenGenerator tokenGenerator,
        IRefreshTokenService refreshTokenService,
        IUnitOfWork unitOfWork,
        IPaymentService paymentService,
        ITenantContext tenantContext,
        ILogger<CustomerAccountService> logger,
        IInternationalTransferConsentService dataTransferConsent,
        IDataTransferConsentRepository dataTransferConsents)
    {
        _customerRepository = customerRepository;
        _orderRepository = orderRepository;
        _storeRepository = storeRepository;
        _cartRepository = cartRepository;
        _withdrawalRepository = withdrawalRepository;
        _passwordHasher = passwordHasher;
        _tokenGenerator = tokenGenerator;
        _refreshTokenService = refreshTokenService;
        _unitOfWork = unitOfWork;
        _paymentService = paymentService;
        _tenantContext = tenantContext;
        _logger = logger;
        _dataTransferConsent = dataTransferConsent;
        _dataTransferConsents = dataTransferConsents;
    }

    public async Task<ErrorOr<CustomerAuthResult>> RegisterAsync(
        CustomerRegisterRequest request,
        string? deviceFingerprint = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var fullName = request.FullName?.Trim() ?? string.Empty;

        if (_dataTransferConsent.Reject(request.DataTransferConsentVersion) is { } consentRejection)
            return Error.Validation(consentRejection.Code, consentRejection.Message);

        if (email.Length == 0 || !EmailRegex.IsMatch(email))
            return Error.Validation("Customer.Email", "A valid email address is required.");

        if (string.IsNullOrWhiteSpace(request.Password) || !IsPasswordStrongEnough(request.Password))
            return Error.Validation("Customer.Password", "Password must be at least 8 characters long and contain at least one letter and one digit.");

        if (fullName.Length == 0)
            return Error.Validation("Customer.FullName", "Full name is required.");

        var existing = await _customerRepository.GetByEmailAsync(email, cancellationToken);
        if (existing is not null)
            return Error.Conflict("Customer.Email", "An account with this email already exists.");

        var customer = new Customer(
            Guid.NewGuid(),
            email,
            _passwordHasher.Hash(request.Password),
            fullName,
            string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim());

        await _customerRepository.AddAsync(customer, cancellationToken);

        if (_dataTransferConsent.ForCustomer(customer.Id, ipAddress, userAgent) is { } dataTransferConsent)
            _dataTransferConsents.Add(dataTransferConsent);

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
            if (customer is null)
                _passwordHasher.Verify(request.Password, DummyPasswordHash);

            return Error.Failure("Customer.InvalidCredentials", GenericInvalidCredentialsError);
        }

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

        await _refreshTokenService.RevokeAllForCustomerExceptFamilyAsync(customer.Id, currentRefreshToken ?? string.Empty, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success;
    }


    public const int MaxSavedAddresses = 20;

    public async Task<ErrorOr<IReadOnlyList<CustomerAddressDto>>> GetAddressesAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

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

        var isDefault = request.IsDefault || customer.Addresses.Count == 0;

        try
        {
            var address = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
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
                    foreach (var existing in customer.Addresses.Where(a => a.IsDefault))
                    {
                        existing.SetDefault(false);
                    }

                    await _unitOfWork.SaveChangesAsync(ct);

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


    public async Task<ErrorOr<PaginatedResponse<CustomerOrderDto>>> GetOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetByIdAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        List<EcommerceOrder> items;
        int totalCount;
        using (_tenantContext.RunAsPlatform("customer-orders-list"))
        {
            (items, totalCount) = await _orderRepository.GetByCustomerPaginatedAsync(customerId, page, pageSize, cancellationToken);
        }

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
        EcommerceOrder? order;
        using (_tenantContext.RunAsPlatform("customer-order-detail"))
        {
            order = await _orderRepository.GetByCustomerAndIdAsync(customerId, orderId, cancellationToken);
        }

        if (order is null)
            return Error.NotFound("Order.NotFound", "Order not found.");

        var store = await _storeRepository.GetByIdAsync(order.StoreId, cancellationToken);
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
        EcommerceOrder? order;
        using (_tenantContext.RunAsPlatform("customer-order-pay-now-resolve"))
        {
            order = await _orderRepository.GetByCustomerAndIdAsync(customerId, orderId, cancellationToken);
        }

        if (order is null)
            return Error.NotFound("Order.NotFound", "Order not found.");

        if (order.Status is not (EcommerceOrderStatus.PendingPayment or EcommerceOrderStatus.Failed))
            return Error.Validation("Order.PaymentPreference", "Este pedido ya no se puede pagar en línea.");

        try
        {
            using (_tenantContext.RunAs(order.StoreId, "customer-order-pay-now"))
            {
                var (initPoint, preferenceId) = await _paymentService.CreateAccountPaymentPreferenceAsync(order.Id, order, cancellationToken);
                return new PaymentPreferenceResponse
                {
                    InitPoint = initPoint,
                    PreferenceId = preferenceId,
                    PublicKey = string.Empty
                };
            }
        }
        catch (DomainValidationException ex)
        {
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


    public async Task<ErrorOr<CustomerDataExportDto>> ExportDataAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetWithAddressesAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsActive)
            return Error.NotFound("Customer.NotFound", "Customer not found.");

        List<EcommerceOrder> orders;
        List<EcommerceCart> carts;
        List<OrderWithdrawalRequest> withdrawalRequests;
        using (_tenantContext.RunAsPlatform("customer-data-export"))
        {
            orders = await _orderRepository.GetByCustomerForExportAsync(customerId, cancellationToken);
            carts = await _cartRepository.GetByCustomerForExportAsync(customerId, cancellationToken);
            withdrawalRequests = await _withdrawalRepository.GetByCustomerForExportAsync(customerId, cancellationToken);
        }

        var sessions = await _refreshTokenService.GetSessionsForCustomerAsync(customerId, cancellationToken);
        var dataTransferConsents = await _dataTransferConsents.ListByCustomerAsync(customerId, cancellationToken);

        var storeIds = orders.Select(o => o.StoreId)
            .Concat(carts.Select(c => c.StoreId))
            .Concat(withdrawalRequests.Select(w => w.StoreId))
            .Distinct();
        var storesById = await LoadStoresByIdAsync(storeIds, cancellationToken);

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
            Orders = orders.Select(o => ToExportOrderDto(o, storesById)).ToList(),
            Carts = carts.Select(c => new CustomerDataExportCartDto
            {
                StoreId = c.StoreId,
                StoreName = storesById.TryGetValue(c.StoreId, out var cartStore) ? cartStore.Name : string.Empty,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt,
                Items = c.Items.Select(i => new CustomerDataExportCartItemDto
                {
                    ProductName = i.ProductName,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    LineTotal = i.LineTotal
                }).ToList()
            }).ToList(),
            WithdrawalRequests = withdrawalRequests.Select(w => ToExportWithdrawalDto(w, storesById)).ToList(),
            Sessions = sessions.Select(s => new CustomerDataExportSessionDto
            {
                DeviceFingerprint = s.DeviceFingerprint,
                CreatedAt = s.CreatedAt,
                ExpiresAt = s.ExpiresAt,
                RevokedAt = s.RevokedAt
            }).ToList(),
            DataTransferConsents = dataTransferConsents.Select(ToExportDto).ToList()
        };
    }

    public async Task<ErrorOr<GuestOrderDataExportDto>> ExportGuestOrderDataAsync(
        GuestOrderDataRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        if (request.OrderId == Guid.Empty || normalizedEmail.Length == 0 || !EmailRegex.IsMatch(normalizedEmail))
            return Error.NotFound("GuestOrder.NotFound", GuestOrderNotFoundError);

        EcommerceOrder? order;
        List<OrderWithdrawalRequest> withdrawalRequests;
        using (_tenantContext.RunAsPlatform("guest-order-data-export"))
        {
            order = await _orderRepository.GetByIdForGuestExportAsync(request.OrderId, cancellationToken);
            if (!IsVerifiedGuestOrder(order, normalizedEmail))
                return Error.NotFound("GuestOrder.NotFound", GuestOrderNotFoundError);

            withdrawalRequests = await _withdrawalRepository.GetByOrderForExportAsync(order!.Id, cancellationToken);
        }

        var dataTransferConsents = await _dataTransferConsents.ListByOrderAsync(order.Id, cancellationToken);
        var storesById = await LoadStoresByIdAsync([order.StoreId], cancellationToken);

        return new GuestOrderDataExportDto
        {
            GeneratedAt = DateTime.UtcNow,
            Buyer = new GuestOrderDataExportBuyerDto
            {
                FullName = order.CustomerName,
                Email = order.CustomerEmail,
                Phone = order.CustomerPhone
            },
            Orders = [ToExportOrderDto(order, storesById)],
            WithdrawalRequests = withdrawalRequests.Select(w => ToExportWithdrawalDto(w, storesById)).ToList(),
            DataTransferConsents = dataTransferConsents.Select(ToExportDto).ToList()
        };
    }

    public async Task<ErrorOr<Success>> AnonymizeGuestOrderAsync(
        GuestOrderDataRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        if (request.OrderId == Guid.Empty || normalizedEmail.Length == 0 || !EmailRegex.IsMatch(normalizedEmail))
            return Error.NotFound("GuestOrder.NotFound", GuestOrderNotFoundError);

        EcommerceOrder? order;
        List<OrderWithdrawalRequest> withdrawalRequests;
        using (_tenantContext.RunAsPlatform("guest-order-anonymize"))
        {
            order = await _orderRepository.GetByIdForGuestAnonymizationAsync(request.OrderId, cancellationToken);
            if (!IsVerifiedGuestOrder(order, normalizedEmail))
                return Error.NotFound("GuestOrder.NotFound", GuestOrderNotFoundError);

            if (order!.Status is EcommerceOrderStatus.PendingPayment or EcommerceOrderStatus.Paid)
                return Error.Conflict(
                    "GuestOrder.ActiveOrder",
                    "El pedido está en curso. Esperá a que se complete o se cancele antes de anonimizar sus datos.");

            withdrawalRequests = await _withdrawalRepository.GetByOrderForAnonymizationAsync(order.Id, cancellationToken);
        }

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            order.AnonymizeCustomerData();

            var now = DateTime.UtcNow;
            foreach (var withdrawal in withdrawalRequests)
            {
                withdrawal.AnonymizeBuyer(now);
            }

            await _dataTransferConsents.RemoveForOrderAsync(order.Id, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

        _logger.LogInformation("Guest order data anonymized (OrderId {OrderId}).", order.Id);
        return Result.Success;
    }

    private static bool IsVerifiedGuestOrder(EcommerceOrder? order, string normalizedEmail)
    {
        if (order is null || order.CustomerId is not null)
            return false;

        var orderEmail = NormalizeEmail(order.CustomerEmail);
        if (orderEmail.Length == 0 || orderEmail.EndsWith(DeletedEmailDomainSuffix, StringComparison.Ordinal))
            return false;

        return string.Equals(orderEmail, normalizedEmail, StringComparison.Ordinal);
    }

    private async Task<Dictionary<Guid, Store>> LoadStoresByIdAsync(
        IEnumerable<Guid> storeIds,
        CancellationToken cancellationToken)
    {
        var storesById = new Dictionary<Guid, Store>();
        foreach (var storeId in storeIds.Distinct())
        {
            var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
            if (store is not null)
            {
                storesById[storeId] = store;
            }
        }

        return storesById;
    }

    private static CustomerDataExportOrderDto ToExportOrderDto(
        EcommerceOrder order,
        IReadOnlyDictionary<Guid, Store> storesById) => new()
        {
            OrderId = order.Id,
            StoreName = storesById.TryGetValue(order.StoreId, out var store) ? store.Name : string.Empty,
            Status = order.Status.ToString(),
            PaymentStatus = order.PaymentStatus.ToString(),
            PaymentMethod = order.PaymentMethod.ToString(),
            FulfillmentMethod = order.FulfillmentMethod.ToString(),
            SubTotal = order.SubTotal,
            TaxTotal = order.TaxTotal,
            Total = order.Total,
            CreatedAt = order.CreatedAt,
            PaidAt = order.PaidAt,
            ShippingAddressLine1 = order.ShippingAddressLine1,
            ShippingAddressLine2 = order.ShippingAddressLine2,
            City = order.City,
            StateOrProvince = order.StateOrProvince,
            PostalCode = order.PostalCode,
            Notes = order.Notes,
            Items = order.Items.Select(i => new CustomerDataExportOrderItemDto
            {
                ProductName = i.ProductName,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                LineTotal = i.LineTotal
            }).ToList(),
            Payments = order.PaymentTransactions
            .OrderBy(t => t.CreatedAt)
            .Select(t => new CustomerDataExportPaymentDto
            {
                Provider = t.Provider,
                ProviderPaymentId = t.ProviderPaymentId,
                Status = t.Status.ToString(),
                Amount = t.Amount,
                RefundedAmount = t.RefundedAmount,
                CreatedAt = t.CreatedAt,
                CompletedAt = t.CompletedAt
            }).ToList()
        };

    private static CustomerDataExportWithdrawalRequestDto ToExportWithdrawalDto(
        OrderWithdrawalRequest withdrawal,
        IReadOnlyDictionary<Guid, Store> storesById) => new()
        {
            OrderId = withdrawal.OrderId,
            StoreName = storesById.TryGetValue(withdrawal.StoreId, out var withdrawalStore) ? withdrawalStore.Name : string.Empty,
            Status = withdrawal.Status.ToString(),
            BuyerName = withdrawal.BuyerName,
            BuyerEmail = withdrawal.BuyerEmail,
            ClaimCode = withdrawal.ClaimCode,
            Reason = withdrawal.Reason,
            RejectionReason = withdrawal.RejectionReason,
            RequestedAt = withdrawal.RequestedAt,
            MerchantResponseDeadlineAt = withdrawal.MerchantResponseDeadlineAt,
            ResolvedAt = withdrawal.ResolvedAt,
            RefundedAmount = withdrawal.RefundedAmount
        };

    private static CustomerDataExportConsentDto ToExportDto(DataTransferConsent consent) => new()
    {
        SubjectKind = consent.SubjectKind.ToString(),
        OrderId = consent.OrderId,
        ConsentedAt = consent.ConsentedAtUtc,
        TextVersion = consent.TextVersion,
        Provider = consent.Provider,
        Country = consent.Country
    };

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
        List<OrderWithdrawalRequest> withdrawalRequests;
        using (_tenantContext.RunAsPlatform("customer-account-delete"))
        {
            orders = await _orderRepository.GetByCustomerForAnonymizationAsync(customerId, cancellationToken);
            withdrawalRequests = await _withdrawalRepository.GetByCustomerForAnonymizationAsync(customerId, cancellationToken);
        }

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

            foreach (var withdrawal in withdrawalRequests)
            {
                withdrawal.AnonymizeBuyer(DateTime.UtcNow);
            }

            await _customerRepository.RemoveAddressesAsync(customerId, ct);
            await _dataTransferConsents.RemoveForCustomerAsync(customerId, ct);

            using (_tenantContext.RunAsPlatform("customer-account-delete"))
            {
                await _cartRepository.AnonymizeCustomerCartsAsync(customerId, ct);
            }

            await _unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

        await _refreshTokenService.ForgetCustomerSessionsAsync(customerId, cancellationToken);

        _logger.LogInformation("Customer account deleted and anonymized (CustomerId {CustomerId}).", customerId);
        return Result.Success;
    }
}
