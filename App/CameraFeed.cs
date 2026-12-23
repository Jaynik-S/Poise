using System.Windows.Threading;

namespace Poise;

// A single worker owns a camera and reuses a lazily loaded model across restarts.
// Waiting for the UI before reusing the buffers bounds the queue to one frame, even when the UI is busy.
internal sealed class CameraFeed(
    Dispatcher dispatcher,
    Func<PoseEstimator>? createEstimator = null,
    TimeSpan? idleTimeout = null) : IAsyncDisposable
{
    private readonly Func<PoseEstimator> createEstimator = createEstimator ?? (static () => new PoseEstimator());
    private readonly TimeSpan idleTimeout = idleTimeout ?? TimeSpan.FromMinutes(5);
    private readonly Lock gate = new();
    private readonly SemaphoreSlim modelGate = new(1, 1);
    private CancellationTokenSource? cancellation;
    private CancellationTokenSource? idleCancellation;
    private Task worker = Task.CompletedTask;
    private Task idleTask = Task.CompletedTask;
    private Task? disposeTask;
    private PoseEstimator? model;
    private int modelLoadCount;
    private long generation;
    private bool disposed;
    public volatile bool Preview;

    internal bool HasModel
    {
        get
        {
            lock (gate) return model != null;
        }
    }

    internal int ModelLoadCount
    {
        get
        {
            lock (gate) return modelLoadCount;
        }
    }

    public Task Stop()
    {
        lock (gate)
        {
            cancellation?.Cancel();
            cancellation = null;
            return worker;
        }
    }

    public void Start(CameraDevice? requested, Action<CameraDevice> connected,
        Action<Pose?, byte[], int, int> update, Action<Exception> failed)
    {
        lock (gate)
        {
            if (disposed) return;
            var myGeneration = ++generation;
            cancellation?.Cancel();
            cancellation = null;
            idleCancellation?.Cancel();
            idleCancellation = null;
            var previous = worker;
            var source = cancellation = new();
            var token = source.Token;
            worker = Task.Run(() => RunAsync(previous, requested, connected, update, failed, source, token, myGeneration));
        }
    }

    private async Task RunAsync(Task previous, CameraDevice? requested, Action<CameraDevice> connected,
        Action<Pose?, byte[], int, int> update, Action<Exception> failed,
        CancellationTokenSource source, CancellationToken token, long myGeneration)
    {
        try
        {
            try { await previous; } catch { }
            token.ThrowIfCancellationRequested();
            var devices = await CameraDevice.ListAsync();
            var device = requested == null ? devices.FirstOrDefault() : devices.FirstOrDefault(d => d.Id == requested.Id);
            if (device == null) throw new InvalidOperationException("Connect your camera or choose another in Edit profile.");
            token.ThrowIfCancellationRequested();
            await using var camera = new Camera();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                await camera.OpenAsync(device, timeout.Token);
            }
            token.ThrowIfCancellationRequested();
            var estimator = await GetOrCreateModelAsync(token);
            token.ThrowIfCancellationRequested();
            await dispatcher.InvokeAsync(() => connected(device), DispatcherPriority.Normal, token);
            bool tracking = false;
            while (!token.IsCancellationRequested)
            {
                int delay = 80;
                if (camera.TryRead())
                {
                    Pose? pose;
                    await modelGate.WaitAsync(token);
                    try
                    {
                        pose = estimator.Estimate(camera.Pixels, camera.Width, camera.Height);
                    }
                    finally
                    {
                        modelGate.Release();
                    }
                    await dispatcher.InvokeAsync(() => update(pose, camera.Pixels, camera.Width, camera.Height),
                        DispatcherPriority.Background, token);
                    delay = Preview ? 155 : pose != null || tracking ? 480 : 950;
                    tracking = pose != null;
                }
                await Task.Delay(delay, token);
            }
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested && !dispatcher.HasShutdownStarted)
            {
                try
                {
                    await dispatcher.InvokeAsync(() => { if (!token.IsCancellationRequested) failed(ex); });
                }
                catch (OperationCanceledException)
                {
                }
            }
        }
        finally
        {
            lock (gate)
            {
                if (cancellation == source) cancellation = null;
                if (!disposed && generation == myGeneration && model != null)
                    ScheduleIdleReleaseLocked(myGeneration);
            }
            source.Dispose();
        }
    }

    private async Task<PoseEstimator> GetOrCreateModelAsync(CancellationToken token)
    {
        await modelGate.WaitAsync(token);
        try
        {
            if (model != null) return model;
            token.ThrowIfCancellationRequested();
            var created = createEstimator();
            lock (gate)
            {
                model = created;
                modelLoadCount++;
            }
            return created;
        }
        finally
        {
            modelGate.Release();
        }
    }

    private void ScheduleIdleReleaseLocked(long expectedGeneration)
    {
        idleCancellation?.Cancel();
        var previousIdle = idleTask;
        var idleSource = idleCancellation = new();
        var idleToken = idleSource.Token;
        idleTask = Task.Run(async () =>
        {
            try
            {
                try { await previousIdle; } catch { }
                await Task.Delay(idleTimeout, idleToken);
                await modelGate.WaitAsync(idleToken);
                try
                {
                    PoseEstimator? toDispose = null;
                    lock (gate)
                    {
                        if (!disposed && generation == expectedGeneration && !idleToken.IsCancellationRequested)
                        {
                            toDispose = model;
                            model = null;
                        }
                    }
                    toDispose?.Dispose();
                }
                finally
                {
                    modelGate.Release();
                }
            }
            catch (OperationCanceledException) when (idleToken.IsCancellationRequested)
            {
            }
            finally
            {
                lock (gate)
                {
                    if (idleCancellation == idleSource) idleCancellation = null;
                }
                idleSource.Dispose();
            }
        });
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (disposeTask != null) return new ValueTask(disposeTask);
            disposed = true;
            generation++;
            cancellation?.Cancel();
            cancellation = null;
            idleCancellation?.Cancel();
            idleCancellation = null;
            disposeTask = DisposeCoreAsync(worker, idleTask);
            return new ValueTask(disposeTask);
        }
    }

    private async Task DisposeCoreAsync(Task activeWorker, Task activeIdle)
    {
        try { await activeWorker; } catch { }
        try { await activeIdle; } catch { }
        await modelGate.WaitAsync();
        try
        {
            PoseEstimator? toDispose;
            lock (gate)
            {
                toDispose = model;
                model = null;
            }
            toDispose?.Dispose();
        }
        finally
        {
            modelGate.Release();
            modelGate.Dispose();
        }
    }
}
