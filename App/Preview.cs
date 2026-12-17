using System.Windows.Media.Imaging;

namespace Poise;

public sealed class Preview : FrameworkElement
{
    private WriteableBitmap? bitmap;
    private Pose? pose;
    private static readonly Pen Link = new(new SolidColorBrush(Color.FromArgb(178, 124, 255, 216)), 2);
    private static readonly Pen Outline = new(new SolidColorBrush(Color.FromArgb(190, 24, 45, 64)), 1.5);

    internal void Update(byte[] pixels, int width, int height, Pose? landmarks)
    {
        if (bitmap?.PixelWidth != width || bitmap.PixelHeight != height)
            bitmap = new(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new(0, 0, width, height), pixels, width * 4, 0);
        pose = landmarks;
        InvalidateVisual();
    }

    public void Clear()
    {
        bitmap = null;
        pose = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (bitmap == null) return;
        double h = Math.Min(ActualHeight, ActualWidth * bitmap.PixelHeight / bitmap.PixelWidth);
        double w = h * bitmap.PixelWidth / bitmap.PixelHeight;
        double top = (ActualHeight - h) / 2;
        dc.PushTransform(new ScaleTransform(-1, 1, ActualWidth / 2, 0));
        dc.DrawImage(bitmap, new Rect((ActualWidth - w) / 2, top, w, h));
        dc.Pop();
        if (pose == null || Posture.Measure(pose) is not { } measures) return;
        Point At(Joint p) => new(ActualWidth / 2 - p.X * h, top + p.Y * h);
        void Mark(Joint p) => dc.DrawEllipse(Brushes.Aquamarine, Outline, At(p), 3.6, 3.6);
        void Join(Joint a, Joint b) => dc.DrawLine(Link, At(a), At(b));
        var left = pose.LeftShoulder;
        var right = pose.RightShoulder;
        Join(pose.Head.LeftEye, pose.Head.RightEye);
        Mark(pose.Head.LeftEye);
        Mark(pose.Head.RightEye);
        if (measures.ShoulderSlope != null) Join(left, right);
        if (measures.TrunkLean != null)
        {
            Join(left, pose.LeftHip);
            Join(right, pose.RightHip);
            Join(pose.LeftHip, pose.RightHip);
            Mark(pose.LeftHip);
            Mark(pose.RightHip);
        }
        if (measures.LeftGap != null) Mark(left);
        if (measures.RightGap != null) Mark(right);
    }
}
