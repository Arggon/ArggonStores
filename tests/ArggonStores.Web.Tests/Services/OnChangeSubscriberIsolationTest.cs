using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Moq;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Subscriber error isolation for the <c>OnChange</c> state containers
/// (spec state-container-error-isolation-105): a subscriber that throws during a
/// notification must neither prevent co-subscribers later in the invocation list
/// from being notified nor propagate the exception to the code that mutated the
/// state. This applies the same isolation the <see cref="CartStateBase{TItem}"/>
/// containers already have to <see cref="AuthState"/>,
/// <see cref="CustomerSessionState"/>, and <see cref="ToastService"/>.
/// </summary>
public class OnChangeSubscriberIsolationTest
{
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

    private static AuthState CreateAuthState() => new(
        new LocalStorage(new FakeJsRuntime()),
        new HttpClient(),
        Mock.Of<ITokenManager>(),
        Mock.Of<IBroadcastChannelService>(),
        Mock.Of<NavigationManager>(),
        Mock.Of<IQueryCacheService>(),
        NullLogger<AuthState>.Instance);

    private static CustomerSessionState CreateCustomerSessionState()
    {
        var httpClient = new HttpClient { BaseAddress = new Uri("http://api.test/") };
        return new CustomerSessionState(
            httpClient,
            new JsonSerializerOptions(JsonSerializerDefaults.Web),
            NullLogger<CustomerSessionState>.Instance);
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
