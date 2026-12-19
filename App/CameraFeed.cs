using System.Windows.Threading;

namespace Poise;

// A single worker owns a camera and model. Waiting for the UI before reusing
// the buffers bounds the queue to one frame, even when the UI is busy.
internal sealed class CameraFeed(Dispatcher dispatcher)
{
    private CancellationTokenSource? cancellation;
    private Task worker = Task.CompletedTask;
    public volatile bool Preview;

    public Task Stop()
    {
        cancellation?.Cancel();
        cancellation = null;
        return worker;
    }

    public void Start(CameraDevice? requested, Action<CameraDevice> connected,
        Action<Pose?, byte[], int, int> update, Action<Exception> failed)
    {
        var previous = Stop();
        var source = cancellation = new();
        var token = source.Token;
        worker = Task.Run(async () =>
        {
            await previous;
            try
            {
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
                using var model = new PoseEstimator();
                await dispatcher.InvokeAsync(() => connected(device), DispatcherPriority.Normal, token);
                bool tracking = false;
                while (!token.IsCancellationRequested)
                {
                    int delay = 80;
                    if (camera.TryRead())
                    {
                        var pose = model.Estimate(camera.Pixels, camera.Width, camera.Height);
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
                    catch (TaskCanceledException) { }
                }
            }
            finally
            {
                if (!dispatcher.HasShutdownStarted)
                {
                    try
                    {
                        await dispatcher.InvokeAsync(() =>
                        {
                            if (cancellation == source) cancellation = null;
                        });
                    }
                    catch (TaskCanceledException) { }
                }
                Interlocked.CompareExchange(ref cancellation, null, source);
                source.Dispose();
            }
        });
    }
}
