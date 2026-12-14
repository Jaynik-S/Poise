using Plumb;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using var model = new PoseEstimator();
var photo = new BitmapImage(new Uri(Path.Join(AppContext.BaseDirectory, "astronaut.png")));
var image = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
var blank = model.Estimate(pixels, image.PixelWidth, image.PixelHeight);
image.CopyPixels(pixels, image.PixelWidth * 4, 0);
var person = model.Estimate(pixels, image.PixelWidth, image.PixelHeight);


Check(person is not null && person.LeftShoulder.Seen && person.RightShoulder.Seen && blank is null, "photo and empty frame");
var close = new CroppedBitmap(image, new System.Windows.Int32Rect(75, 15, 300, 200));
var closePixels = new byte[300 * 200 * 4];
close.CopyPixels(closePixels, 300 * 4, 0);
Check(model.Estimate(closePixels, 300, 200)?.Head.Valid == true, "tight face crop");
var sw = Stopwatch.StartNew();
for (int i = 0; i < 30; i++) model.Estimate(pixels, image.PixelWidth, image.PixelHeight);
Console.WriteLine($"Average inference: {sw.Elapsed.TotalMilliseconds / 30:F1} ms");
if (args.Contains("--camera"))
{
    var devices = await CameraDevice.ListAsync();
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    for (int run = 0; run < 2; run++)
    {
        await using var camera = new Camera();
        await camera.OpenAsync(devices.First(), timeout.Token);
        int frames = 0, face = 0, shoulders = 0;
        for (int i = 0; i < 12; i++)
        {
            await Task.Delay(200, timeout.Token);
            if (!camera.TryRead()) continue;
            var pose = model.Estimate(camera.Pixels, camera.Width, camera.Height);
            frames++;
            if (pose != null) face++;
            if (pose != null && pose.LeftShoulder.Seen && pose.RightShoulder.Seen) shoulders++;
        }
        Console.WriteLine($"{devices[0].Name}: {camera.Width}x{camera.Height}, {frames} frames, {face} faces, {shoulders} shoulder pairs");
        Check(frames >= 6, "camera open, read and release");
    }
}
static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + label);
    Console.WriteLine("PASS: " + label);
}
