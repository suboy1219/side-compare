using System.Diagnostics;

namespace SideCompare.Directories;

public enum CompareSpeedMode
{
    Auto,
    Full
}

public static class ComparePerformance
{
    public const int FullSpeedMaxDegree = 32;
    public const int AutoBufferSize = 64 * 1024;
    public const int FullBufferSize = 1024 * 1024;
    public const long AutoBytesPerSecond = 32L * 1024 * 1024;

    public static int MaxDegreeOfParallelism(CompareSpeedMode mode, int processorCount)
    {
        processorCount = Math.Max(1, processorCount);
        return mode == CompareSpeedMode.Full
            ? Math.Clamp(processorCount * 2, 2, FullSpeedMaxDegree)
            : 1;
    }

    public static int BufferSize(CompareSpeedMode mode) =>
        mode == CompareSpeedMode.Full ? FullBufferSize : AutoBufferSize;

    public static ReadThrottle CreateThrottle() => new(AutoBytesPerSecond);
}

public sealed class CompareSpeedControl
{
    private int _mode;

    public CompareSpeedControl(CompareSpeedMode mode)
    {
        _mode = (int)mode;
    }

    public CompareSpeedMode Mode
    {
        get => (CompareSpeedMode)Volatile.Read(ref _mode);
        set => Volatile.Write(ref _mode, (int)value);
    }
}

public sealed class ConcurrencyGate
{
    private readonly object _sync = new();
    private readonly Queue<TaskCompletionSource<bool>> _waiters = new();
    private int _limit;
    private int _active;

    public ConcurrencyGate(int limit)
    {
        _limit = Math.Max(1, limit);
    }

    public void SetLimit(int limit)
    {
        lock (_sync)
        {
            _limit = Math.Max(1, limit);
            Pump();
        }
    }

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource<bool> waiter;
        lock (_sync)
        {
            if (_active < _limit)
            {
                _active++;
                return;
            }

            waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Enqueue(waiter);
        }

        using var registration = cancellationToken.Register(
            static state => ((TaskCompletionSource<bool>)state!).TrySetCanceled(),
            waiter);
        await waiter.Task.ConfigureAwait(false);
    }

    public void Release()
    {
        lock (_sync)
        {
            if (_active > 0)
            {
                _active--;
            }

            Pump();
        }
    }

    private void Pump()
    {
        while (_active < _limit && _waiters.Count > 0)
        {
            var waiter = _waiters.Dequeue();
            if (waiter.TrySetResult(true))
            {
                _active++;
            }
        }
    }
}

public sealed class ReadThrottle
{
    private const long CheckBytes = 1024 * 1024;

    private readonly object _sync = new();
    private readonly long _bytesPerSecond;
    private long _bytesSinceCheck;
    private long _lastCheckTimestamp = Stopwatch.GetTimestamp();

    public ReadThrottle(long bytesPerSecond)
    {
        _bytesPerSecond = Math.Max(1, bytesPerSecond);
    }

    public void Account(long bytes)
    {
        if (bytes <= 0)
        {
            return;
        }

        int sleepMs;
        lock (_sync)
        {
            _bytesSinceCheck += bytes;
            if (_bytesSinceCheck < CheckBytes)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();
            double elapsedMs = (now - _lastCheckTimestamp) * 1000.0 / Stopwatch.Frequency;
            double expectedMs = _bytesSinceCheck * 1000.0 / _bytesPerSecond;
            sleepMs = elapsedMs < expectedMs - 1
                ? (int)Math.Min(expectedMs - elapsedMs, 250)
                : 0;
            _bytesSinceCheck = 0;
            _lastCheckTimestamp = now + (long)(sleepMs / 1000.0 * Stopwatch.Frequency);
        }

        if (sleepMs > 0)
        {
            Thread.Sleep(sleepMs);
        }
    }

    public void Idle()
    {
        lock (_sync)
        {
            _bytesSinceCheck = 0;
            _lastCheckTimestamp = Stopwatch.GetTimestamp();
        }
    }
}
