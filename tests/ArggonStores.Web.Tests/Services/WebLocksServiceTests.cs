using ArggonStores.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using Moq;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Unit tests for the Web Locks interop (<see cref="WebLocksService"/>) — the
/// cross-tab mutex TokenManager holds around renewals. The JS module seam is
/// faked; the degradation contract is the point of the suite: a missing module,
/// a browser without navigator.locks, or a refused lock request must degrade to
/// running the work WITHOUT the mutex (never fail or deadlock the renewal),
/// while the granted-lock path runs the work exactly once and surfaces its
/// outcome (result or exception).
/// </summary>
public class WebLocksServiceTests
{
    private static (WebLocksService Service, Mock<IJSObjectReference> Module, Mock<IJSInProcessRuntime> JsRuntime)
        CreateService(Action<Mock<IJSObjectReference>>? configureModule = null)
    {
        var module = new Mock<IJSObjectReference>(MockBehavior.Strict);
        configureModule?.Invoke(module);

        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(module.Object);

        var service = new WebLocksService(jsRuntime.Object, NullLogger<WebLocksService>.Instance);
        return (service, module, jsRuntime);
    }

    private static void SetupLockGranted(Mock<IJSObjectReference> module, WebLocksService service)
    {
        // Simulate the real JS semantics: the .NET callback (RunLockedAsync) runs
        // to completion WHILE the lock is held, and only then does requestLock's
        // promise resolve with true.
        module
            .Setup(m => m.InvokeAsync<bool>("requestLock", It.IsAny<object?[]?>()))
            .Returns((string _, object?[]? args) =>
            {
                var operationId = (int)args![2]!;
                return new ValueTask<bool>(RunLockedThenResolve(service, operationId));
            });
    }

    private static async Task<bool> RunLockedThenResolve(WebLocksService service, int operationId)
    {
        await service.RunLockedAsync(operationId);
        return true;
    }

    [Fact]
    public async Task ExecuteWithLockAsync_LockGranted_RunsWorkExactlyOnceAndReturnsResult()
    {
        var (service, module, _) = CreateService();
        SetupLockGranted(module, service);
        var workRuns = 0;

        var result = await service.ExecuteWithLockAsync("test:lock", async () =>
        {
            Interlocked.Increment(ref workRuns);
            await Task.Yield();
            return 42;
        }).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(42, result);
        Assert.Equal(1, workRuns);
    }

    [Fact]
    public async Task ExecuteWithLockAsync_LockGranted_WorkExceptionSurfacesToCaller()
    {
        var (service, module, _) = CreateService();
        SetupLockGranted(module, service);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ExecuteWithLockAsync<string>("test:lock", () =>
                throw new InvalidOperationException("boom")).WaitAsync(TimeSpan.FromSeconds(10)));

        Assert.Equal("boom", exception.Message);
    }

    [Fact]
    public async Task ExecuteWithLockAsync_BrowserWithoutNavigatorLocks_RunsWorkWithoutMutex()
    {
        // requestLock resolving false = the JS module found no navigator.locks:
        // degrade to the pre-mutex behavior, by contract.
        var (service, module, _) = CreateService(m => m
            .Setup(x => x.InvokeAsync<bool>("requestLock", It.IsAny<object?[]?>()))
            .Returns(new ValueTask<bool>(false)));
        var workRuns = 0;

        var result = await service.ExecuteWithLockAsync("test:lock", () =>
        {
            Interlocked.Increment(ref workRuns);
            return Task.FromResult("inline");
        }).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("inline", result);
        Assert.Equal(1, workRuns);
    }

    [Fact]
    public async Task ExecuteWithLockAsync_ModuleImportFails_RunsWorkWithoutMutex()
    {
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .Throws(new JSException("module load failed"));
        var service = new WebLocksService(jsRuntime.Object, NullLogger<WebLocksService>.Instance);
        var workRuns = 0;

        var result = await service.ExecuteWithLockAsync("test:lock", () =>
        {
            Interlocked.Increment(ref workRuns);
            return Task.FromResult("degraded");
        }).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("degraded", result);
        Assert.Equal(1, workRuns);
    }

    [Fact]
    public async Task ExecuteWithLockAsync_LockRequestFailsBeforeCallback_RunsWorkWithoutMutex()
    {
        // A refusal BEFORE the callback started means the work never ran under
        // the lock: degrade and run it inline instead of failing the renewal.
        var (service, module, _) = CreateService(m => m
            .Setup(x => x.InvokeAsync<bool>("requestLock", It.IsAny<object?[]?>()))
            .Throws(new JSException("lock request refused")));
        var workRuns = 0;

        var result = await service.ExecuteWithLockAsync("test:lock", () =>
        {
            Interlocked.Increment(ref workRuns);
            return Task.FromResult("degraded");
        }).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("degraded", result);
        Assert.Equal(1, workRuns);
    }

    [Fact]
    public async Task RunLockedAsync_UnknownOperationId_CompletesWithoutThrowing()
    {
        var (service, _, _) = CreateService();

        await service.RunLockedAsync(9999);
    }
}
