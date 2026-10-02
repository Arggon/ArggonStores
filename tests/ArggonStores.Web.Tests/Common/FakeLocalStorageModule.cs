using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Reusable strict-mode fake of the LocalStorage JS module (issue #25, extracted from
/// CartStateTest). Combines the three seams a localStorage-backed service test needs
/// in one place instead of scattering state across the test class:
/// <list type="bullet">
/// <item><b>Store</b>: getItem/setItem are backed by ONE in-memory dictionary, so a
/// value written via setItem is always visible to a later getItem — the mock can never
/// diverge from real localStorage semantics.</item>
/// <item><b>Write log</b>: every setItem invocation is recorded in call order
/// (<see cref="SetItemWrites"/>, args = [key, serializedPayload]); the newest payload
/// is available via <see cref="LastSetItemPayload"/>.</item>
/// <item><b>Signals + gate</b>: one completion Task per setItem invocation
/// (<see cref="SetItemWriteSignals"/>), appended when the write is invoked and completed
/// when the (possibly gated) write finishes. When armed via <see cref="ArmSetItemGate"/>,
/// the FIRST setItem write does not complete until <see cref="CompleteSetItemGate"/> —
/// the same pattern as PosQuickAddServiceTest concurrency tests. Only the FIRST write is
/// gated, so a caller that reaches storage while the gate is still closed is proof it
/// bypassed the mutation gate.</item>
/// </list>
/// Strict mode fails fast on any un-interoped call instead of silently returning
/// default mock values. All TaskCompletionSources use
/// TaskCreationOptions.RunContinuationsAsynchronously so releasing the gate never
/// inlines continuations on the releasing thread — every interleaving stays
/// deterministic, no Task.Delay.
/// </summary>
public sealed class FakeLocalStorageModule
{
    private readonly Mock<IJSObjectReference> _module;
    private readonly Dictionary<string, string?> _storage = new();
    private readonly List<object?[]?> _setItemWrites = new();
    private readonly List<Task> _setItemWriteSignals = new();
    private TaskCompletionSource? _setItemGate;
    private bool _setItemGateConsumed;

    public FakeLocalStorageModule()
    {
        _module = new Mock<IJSObjectReference>(MockBehavior.Strict);
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) =>
            {
                var key = args is [{ } k, ..] ? k.ToString() : null;
                return ValueTask.FromResult(_storage.TryGetValue(key ?? string.Empty, out var value) ? value : null);
            });
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleSetItem(args));
    }

    /// <summary>The mocked JS module object to hand to the JS runtime's "import".</summary>
    public IJSObjectReference Object => _module.Object;

    /// <summary>The underlying mock, for tests that need extra/overriding setups
    /// (e.g. forcing a setItem failure — later setups win in Moq).</summary>
    public Mock<IJSObjectReference> Mock => _module;

    /// <summary>Current in-memory storage contents (read-only view).</summary>
    public IReadOnlyDictionary<string, string?> Storage => _storage;

    /// <summary>Every setItem invocation in call order; args = [key, serializedPayload].</summary>
    public IReadOnlyList<object?[]?> SetItemWrites => _setItemWrites;

    /// <summary>One completion signal per setItem invocation, appended when the write
    /// is invoked and completed when the (possibly gated) write finishes. After advancing
    /// a fake clock, await <see cref="SetItemWriteSignals"/>' newest entry so
    /// post-Advance assertions observe the write AFTER the timer-callback-initiated
    /// flush has fully completed — without relying on the mocked JS runtime completing
    /// synchronously.</summary>
    public IReadOnlyList<Task> SetItemWriteSignals => _setItemWriteSignals;

    /// <summary>Serialized payload of the newest setItem write (throws if none yet).</summary>
    public string LastSetItemPayload => (string)_setItemWrites[^1]![1]!;

    /// <summary>Arms the storage seam for the current test: the next setItem call
    /// freezes until <see cref="CompleteSetItemGate"/> is called.</summary>
    public void ArmSetItemGate()
    {
        _setItemGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _setItemGateConsumed = false;
    }

    /// <summary>Releases the gate armed by <see cref="ArmSetItemGate"/>.</summary>
    public void CompleteSetItemGate() => _setItemGate!.SetResult();

    public ValueTask<IJSVoidResult> HandleSetItem(object?[]? args)
    {
        _setItemWrites.Add(args);
        // Back the store FIRST: even a gated (in-flight) write must become readable by
        // getItem once it completes, mirroring real localStorage write-then-read semantics.
        if (args is [{ } key, { } payload, ..])
            _storage[key.ToString() ?? string.Empty] = payload.ToString();
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _setItemWriteSignals.Add(signal.Task);

        if (_setItemGate is { Task.IsCompleted: false } && !_setItemGateConsumed)
        {
            _setItemGateConsumed = true;
            var gate = _setItemGate;
            return new ValueTask<IJSVoidResult>(
                gate.Task.ContinueWith<IJSVoidResult>(
                    _ =>
                    {
                        signal.SetResult();
                        return global::Moq.Mock.Of<IJSVoidResult>();
                    },
                    TaskScheduler.Default));
        }

        signal.SetResult();
        return new ValueTask<IJSVoidResult>();
    }

    /// <summary>
    /// Removes a key from the in-memory store. The constructor fakes only
    /// getItem/setItem, so tests that exercise a removal path must wire
    /// <c>removeItem</c> on the mock themselves — this is the store half of
    /// that behavior, without it a removal test would assert against a store
    /// the interop never touched (task-remote-logout-stale-shell boot-race
    /// tests pin that a remote logout empties the persisted head).
    /// </summary>
    public bool Remove(string key) => _storage.Remove(key);
}
