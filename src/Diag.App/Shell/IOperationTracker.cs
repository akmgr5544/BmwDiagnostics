namespace Diag.App.Shell;

/// <summary>
/// Knows which operations that must not be cut off are running (later: a scan, a clear, a guided reset), can ask them to stop,
/// and can wait for them to finish. The window uses it when it is asked to close.
/// </summary>
public interface IOperationTracker
{
    bool IsBusy { get; }

    /// <summary>The description given to <see cref="Begin"/> by the operation started last that is still running; null when idle.</summary>
    string? CurrentDescription { get; }

    /// <summary>Marks an operation as running until the returned scope is disposed. The operation should watch <see cref="OperationScope.Token"/>.</summary>
    OperationScope Begin(string description);

    /// <summary>Asks every running operation to stop (cancels their tokens). Like Ctrl+C in the CLI: they stop at the next safe point.</summary>
    void CancelAll();

    /// <summary>Waits until no operation is running. False when <paramref name="timeout"/> passed first.</summary>
    Task<bool> WaitForIdleAsync(TimeSpan timeout);
}

/// <summary>One running operation. Dispose it when the operation has ended (disposing twice counts once).</summary>
public sealed class OperationScope : IDisposable
{
    private readonly Action<OperationScope> _ended;
    private readonly CancellationTokenSource _cts = new();
    private int _disposed;

    internal OperationScope(string description, Action<OperationScope> ended)
    {
        Description = description;
        _ended = ended;
    }

    public string Description { get; }

    /// <summary>Cancelled when the owner decided to stop the operation (for example by closing the window).</summary>
    public CancellationToken Token => _cts.Token;

    internal void Cancel()
    {
        try
        {
            _cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The operation ended just now: nothing left to cancel.
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _ended(this);
        }
    }
}

public sealed class OperationTracker : IOperationTracker
{
    private readonly object _lock = new();
    private readonly List<OperationScope> _active = [];
    private TaskCompletionSource? _idle;

    public bool IsBusy
    {
        get
        {
            lock (_lock)
            {
                return _active.Count > 0;
            }
        }
    }

    public string? CurrentDescription
    {
        get
        {
            lock (_lock)
            {
                return _active.Count > 0 ? _active[^1].Description : null;
            }
        }
    }

    public OperationScope Begin(string description)
    {
        var scope = new OperationScope(description, Ended);
        lock (_lock)
        {
            _active.Add(scope);
        }

        return scope;
    }

    public void CancelAll()
    {
        OperationScope[] running;
        lock (_lock)
        {
            running = [.. _active];
        }

        foreach (var scope in running)
        {
            scope.Cancel();
        }
    }

    public async Task<bool> WaitForIdleAsync(TimeSpan timeout)
    {
        Task idle;
        lock (_lock)
        {
            if (_active.Count == 0)
            {
                return true;
            }

            idle = (_idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }

        return await Task.WhenAny(idle, Task.Delay(timeout)) == idle;
    }

    private void Ended(OperationScope scope)
    {
        lock (_lock)
        {
            _active.Remove(scope);
            if (_active.Count == 0)
            {
                _idle?.TrySetResult();
                _idle = null;
            }
        }
    }
}
