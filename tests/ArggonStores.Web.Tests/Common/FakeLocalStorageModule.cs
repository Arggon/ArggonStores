using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Common;


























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


    public IJSObjectReference Object => _module.Object;



    public Mock<IJSObjectReference> Mock => _module;


    public IReadOnlyDictionary<string, string?> Storage => _storage;


    public IReadOnlyList<object?[]?> SetItemWrites => _setItemWrites;







    public IReadOnlyList<Task> SetItemWriteSignals => _setItemWriteSignals;


    public string LastSetItemPayload => (string)_setItemWrites[^1]![1]!;



    public void ArmSetItemGate()
    {
        _setItemGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _setItemGateConsumed = false;
    }


    public void CompleteSetItemGate() => _setItemGate!.SetResult();

    public ValueTask<IJSVoidResult> HandleSetItem(object?[]? args)
    {
        _setItemWrites.Add(args);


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









    public bool Remove(string key) => _storage.Remove(key);
}
