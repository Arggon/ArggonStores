using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using Moq;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Subscriber error isolation for the state-container notification surfaces
/// (spec state-container-error-isolation-105): every notification routes through the
/// shared <see cref="GuardedOnChange"/> helper, so a subscriber that throws during a
/// notification must neither prevent co-subscribers later in the invocation list
/// from being notified nor propagate the exception to the code that mutated the
/// state. Covered surfaces: <see cref="CartStateBase{TItem}"/> (via
/// <see cref="PosCartState"/>), <see cref="AuthState"/> (<c>OnChange</c> and the
/// <c>OnRefreshNeeded</c> silent-refresh hooks), <see cref="CustomerSessionState"/>,
/// and <see cref="ToastService"/>.
/// </summary>
public class OnChangeSubscriberIsolationTest
{
    // --- CartStateBase (PosCartState) ---

    [Fact]
    public async Task PosCartState_ThrowingEarlySubscriber_DoesNotPreventLaterSubscribersOrBreakMutation()
    {
        var cart = CreatePosCartState();
        var notified = 0;
        cart.OnChange += () => throw new InvalidOperationException("subscriber boom");
        cart.OnChange += () => notified++;

        // AddItem notifies exactly once for a fresh line: the early throwing subscriber
        // must not block the later one nor break the awaited mutation.
        await cart.AddItem(CatalogTestFixtures.MakeProduct());

        Assert.Equal(1, notified);
    }

    [Fact]
    public async Task PosCartState_ThrowingSubscriber_LogsAtDebugLevel()
    {
        var logger = new Mock<ILogger<PosCartState>>();
        var cart = CreatePosCartState(logger.Object);
        cart.OnChange += () => throw new InvalidOperationException("subscriber boom");

        await cart.AddItem(CatalogTestFixtures.MakeProduct());

        logger.Verify(
            l => l.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString()!.Contains("Cart state OnChange subscriber threw")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // --- AuthState ---

    [Fact]
    public async Task AuthState_ThrowingSubscriber_DoesNotPreventCoSubscribersOrBreakInvoker()
    {
        var auth = CreateAuthState();
        var notified = 0;
        auth.OnChange += () => throw new InvalidOperationException("subscriber boom");
        auth.OnChange += () => notified++;

        var response = new LoginResponse
        {
            AccessToken = "not-a-jwt",
            RefreshToken = "refresh",
            User = new UserDto { Username = "admin" },
        };

        // Must complete without throwing; the second subscriber must still have been notified.
        await auth.LoginWithResponseAsync(response);

        Assert.Equal(1, notified);
    }

    [Fact]
    public async Task AuthState_OnRefreshNeeded_ThrowingHandler_DoesNotPreventCoSubscribersOrBreakInvoker()
    {
        var broadcast = new Mock<IBroadcastChannelService>();
        var localStorage = new FakeLocalStorageModule();
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);
        var auth = CreateAuthState(broadcast.Object, jsRuntime.Object);

        // InitializeAsync attaches the broadcast handler; with nothing stored the
        // storage read misses and no HTTP refresh runs.
        await auth.InitializeAsync();

        // Silent-refresh relay precondition: not authenticated, but another tab
        // persisted a refresh head (the cross-tab single source of truth).
        _ = localStorage.HandleSetItem(new object?[] { AuthState.RefreshTokenStorageKey, "pending-refresh" });

        var notified = 0;
        auth.OnRefreshNeeded += () => throw new InvalidOperationException("refresh subscriber boom");
        auth.OnRefreshNeeded += () => notified++;

        // Another tab broadcasts "logged-in": the relay fires OnRefreshNeeded. The
        // throwing handler must be isolated and the co-subscriber still notified.
        broadcast.Raise(b => b.OnMessage += null, "logged-in");

        Assert.Equal(1, notified);
    }

    // --- CustomerSessionState ---

    [Fact]
    public void CustomerSessionState_ThrowingSubscriber_DoesNotPreventCoSubscribersOrBreakInvoker()
    {
        var state = CreateCustomerSessionState();
        var notified = 0;
        state.OnChange += () => throw new InvalidOperationException("subscriber boom");
        state.OnChange += () => notified++;

        state.ApplySignIn("access", new CustomerDto());

        Assert.Equal(1, notified);
    }

    [Fact]
    public void CustomerSessionState_UpdateCustomer_ThrowingSubscriber_DoesNotBreakInvoker()
    {
        var state = CreateCustomerSessionState();
        var notified = 0;
        state.OnChange += () => throw new InvalidOperationException("subscriber boom");
        state.OnChange += () => notified++;

        state.UpdateCustomer(new CustomerDto());

        Assert.Equal(1, notified);
    }

    // --- ToastService ---

    [Fact]
    public void ToastService_ThrowingSubscriber_DoesNotPreventCoSubscribersOrBreakInvoker()
    {
        var service = new ToastService();
        var notified = 0;
        service.OnChange += () => throw new InvalidOperationException("subscriber boom");
        service.OnChange += () => notified++;

        service.Show("Producto agregado al carrito");

        Assert.Equal(1, notified);
    }

    [Fact]
    public void ToastService_Dismiss_ThrowingSubscriber_DoesNotPreventCoSubscribersOrBreakInvoker()
    {
        var service = new ToastService();
        var notified = 0;
        service.OnChange += () => throw new InvalidOperationException("subscriber boom");
        service.OnChange += () => notified++;

        service.Show("Pago registrado");
        notified = 0;
        service.Dismiss();

        Assert.Equal(1, notified);
    }

    [Fact]
    public void ToastService_ThrowingSubscriber_LogsAtDebugLevel()
    {
        var logger = new Mock<ILogger>();
        var service = new ToastService(null, logger.Object);
        service.OnChange += () => throw new InvalidOperationException("subscriber boom");

        service.Show("Producto agregado al carrito");

        logger.Verify(
            l => l.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString()!.Contains("ToastService OnChange subscriber threw")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // --- construction helpers ---

    private static AuthState CreateAuthState(IBroadcastChannelService? broadcast = null, IJSRuntime? jsRuntime = null) => new(
        new LocalStorage(jsRuntime ?? new FakeJsRuntime()),
        Mock.Of<ITokenManager>(),
        broadcast ?? Mock.Of<IBroadcastChannelService>(),
        Mock.Of<IQueryCacheService>(),
        NullLogger<AuthState>.Instance);

    // FakeTimeProvider keeps the debounce timer inert (it never advances, so it never
    // fires) — the notification under test is synchronous inside AddItem.
    private static PosCartState CreatePosCartState(ILogger<PosCartState>? logger = null) =>
        new(new LocalStorage(new FakeJsRuntime()), logger ?? NullLogger<PosCartState>.Instance, new TestFeatureFlags(), new FakeTimeProvider());

    private static CustomerSessionState CreateCustomerSessionState()
    {
        var httpClient = new HttpClient { BaseAddress = new Uri("http://api.test/") };
        return new CustomerSessionState(
            httpClient,
            new JsonSerializerOptions(JsonSerializerDefaults.Web),
            NullLogger<CustomerSessionState>.Instance,
            new FakeSessionHint(hasHint: false),
            new FakeCrossTabLock());
    }

    /// <summary>
    /// Minimal IJSRuntime fake: the "import" call returns a module reference whose
    /// invocations are no-ops, enough for AuthState's localStorage persistence path.
    /// </summary>
    private sealed class FakeJsRuntime : IJSRuntime
    {
        private readonly FakeJsObjectReference _module = new();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, JsonSerializerOptions jsonSerializerOptions, CancellationToken cancellationToken, object?[]? args)
            => InvokeAsync<TValue>(identifier, cancellationToken, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => ValueTask.FromResult(identifier == "import" ? (TValue)(object)_module : default!);
    }

    private sealed class FakeJsObjectReference : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, JsonSerializerOptions jsonSerializerOptions, CancellationToken cancellationToken, object?[]? args) => default;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
