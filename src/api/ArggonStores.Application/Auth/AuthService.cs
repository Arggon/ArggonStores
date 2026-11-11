using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Auth;

public class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenGenerator _tokenGenerator;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IStoreActivityChecker _storeActivityChecker;
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly IStoreAccessEvaluator _evaluator;
    private readonly BillingOptions _billing;
    private readonly TimeProvider _time;

    public AuthService(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        ITokenGenerator tokenGenerator,
        IRefreshTokenService refreshTokenService,
        IStoreActivityChecker storeActivityChecker,
        IStoreSubscriptionAccessCache accessCache,
        IStoreAccessEvaluator evaluator,
        IOptions<BillingOptions> billing,
        TimeProvider? timeProvider = null)
    {
        _storeActivityChecker = storeActivityChecker;
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _tokenGenerator = tokenGenerator;
        _refreshTokenService = refreshTokenService;
        _accessCache = accessCache;
        _evaluator = evaluator;
        _billing = billing.Value;
        _time = timeProvider ?? TimeProvider.System;
    }

    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByUsernameAsync(request.Username, cancellationToken);

        if (user == null || !user.IsActive)
            return null;

        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
            return null;

        // #928: staff of a deactivated store get the same generic failure as bad
        // credentials (checked after the password so it can't be used to enumerate).
        if (user.StoreId is { } storeId && !await _storeActivityChecker.IsActiveAsync(storeId, cancellationToken))
            return null;

        // #973 Slice 2: cashiers cannot sign in when CanStaffCashierLogin is false.
        if (_billing.SubscriptionsEnabled
            && user.Role == UserRole.Cashier
            && user.StoreId is { } cashierStoreId)
        {
            await EnsureCashierLoginAllowedAsync(cashierStoreId, cancellationToken);
        }

        var accessToken = _tokenGenerator.GenerateAccessToken(user.Id, user.Username, user.Role.ToString(), user.StoreId, user.FullName);

        var issuedRefreshToken = await _refreshTokenService.IssueRefreshTokenAsync(user.Id, null, cancellationToken);

        return new LoginResponse
        {
            AccessToken = accessToken,
            RefreshToken = issuedRefreshToken.RawToken,
            User = new UserDto
            {
                Id = user.Id,
                StoreId = user.StoreId,
                Username = user.Username,
                FullName = user.FullName,
                Role = user.Role.ToString()
            }
        };
    }

    public string GenerateAccessToken(Guid userId, string username, string role, Guid? storeId, string? fullName)
    {
        return _tokenGenerator.GenerateAccessToken(userId, username, role, storeId, fullName);
    }

    public async Task EnsureCashierLoginAllowedAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        if (!_billing.SubscriptionsEnabled)
            return;

        var view = await _accessCache.GetAsync(storeId, cancellationToken);
        view ??= StoreSubscriptionView.FromRaw(
            SubscriptionStatus.Cancelled,
            null,
            null,
            DateTime.UnixEpoch);
        var caps = _evaluator.Evaluate(view, _time.GetUtcNow().UtcDateTime);
        if (!caps.CanStaffCashierLogin)
        {
            throw new StoreAccessDeniedException(
                "cashier_access_denied",
                "Cashier login is not allowed for this store's subscription state.");
        }
    }
}
