using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace Poise;

public sealed record CameraDevice(string Id, string Name)
{
    public static async Task<CameraDevice[]> ListAsync()
    {
        var devices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
        return devices.OrderByDescending(d => d.EnclosureLocation?.Panel == Panel.Front)
            .Select(d => new CameraDevice(d.Id, d.Name)).ToArray();
    }
}

public sealed class Camera : IAsyncDisposable
{
    private readonly MediaCapture capture = new();
    private MediaFrameReader? reader;
    private readonly Stopwatch sinceFrame = new();
    private TimeSpan? lastTimestamp;
    public int Width { get; private set; }
    public int Height { get; private set; }
    // Owned by the capture loop. Consume before reading the next frame.
    public byte[] Pixels { get; private set; } = [];

    public async Task OpenAsync(CameraDevice device, CancellationToken token)
    {
        await capture.InitializeAsync(new MediaCaptureInitializationSettings
        {
            VideoDeviceId = device.Id,
            StreamingCaptureMode = StreamingCaptureMode.Video,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu,
            SharingMode = MediaCaptureSharingMode.SharedReadOnly
        }).AsTask(token);
        var source = capture.FrameSources.Values
            .Where(s => s.Info.SourceKind == MediaFrameSourceKind.Color)
            .OrderByDescending(s => s.Info.MediaStreamType == MediaStreamType.VideoPreview)
            .FirstOrDefault() ?? throw new InvalidOperationException("This camera has no color stream.");
        var format = source.CurrentFormat?.VideoFormat;
        if (format is null || format.Width == 0 || format.Height == 0)
            throw new InvalidOperationException("This camera reported an invalid video format.");
        var scale = Math.Min(1.0, 480.0 / Math.Max(format.Width, format.Height));
        var size = new BitmapSize
        {
            Width = Math.Max(2u, (uint)Math.Round(format.Width * scale / 2) * 2),
            Height = Math.Max(2u, (uint)Math.Round(format.Height * scale / 2) * 2)
        };
        reader = await capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8, size).AsTask(token);
        reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
        var status = await reader.StartAsync().AsTask(token);
        if (status != MediaFrameReaderStartStatus.Success)
            throw new InvalidOperationException($"Could not start the camera ({status}).");
        sinceFrame.Start();
    }

    public bool TryRead()
    {
        using var frame = reader!.TryAcquireLatestFrame();
        using var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
        if (bitmap is null || (lastTimestamp.HasValue && frame!.SystemRelativeTime == lastTimestamp))
        {
            if (sinceFrame.Elapsed.TotalSeconds > 5) throw new TimeoutException("The camera stopped sending video.");
            return false;
        }
        lastTimestamp = frame!.SystemRelativeTime;
        sinceFrame.Restart();
        if (Width != bitmap.PixelWidth || Height != bitmap.PixelHeight)
        {
            Width = bitmap.PixelWidth;
            Height = bitmap.PixelHeight;
            Pixels = new byte[Width * Height * 4];
        }
        bitmap.CopyToBuffer(Pixels.AsBuffer());
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (reader != null) await reader.StopAsync();
        }
        finally
        {
            reader?.Dispose();
            capture.Dispose();
            Array.Clear(Pixels);
        }
    }
}
