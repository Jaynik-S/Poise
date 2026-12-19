using System.Windows.Media.Imaging;

namespace Poise;

public sealed class Preview : FrameworkElement
{
    private WriteableBitmap? bitmap;
    private Pose? pose;
    private Posture? measures;
    private int tone; // 0 = aligned (sage), 1 = below target (warm amber), 2 = calibrating (mist)

    private static readonly SolidColorBrush SageFill = Frozen(Color.FromRgb(123, 192, 165));
    private static readonly SolidColorBrush AmberFill = Frozen(Color.FromRgb(217, 155, 102));
    private static readonly SolidColorBrush CalFill = Frozen(Color.FromRgb(139, 182, 199));

    private static readonly Pen SageLink = FrozenPen(Color.FromArgb(196, 123, 192, 165), 2);
    private static readonly Pen AmberLink = FrozenPen(Color.FromArgb(204, 217, 155, 102), 2);
    private static readonly Pen CalLink = FrozenPen(Color.FromArgb(204, 139, 182, 199), 2);
    private static readonly Pen Outline = FrozenPen(Color.FromArgb(205, 17, 20, 19), 1.5);

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static Pen FrozenPen(Color c, double width)
    {
        var p = new Pen(Frozen(c), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    internal void Update(byte[] pixels, int width, int height, Pose? landmarks, Posture? measures, bool below = false, bool calibrating = false)
    {
        if (bitmap?.PixelWidth != width || bitmap.PixelHeight != height)
            bitmap = new(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new(0, 0, width, height), pixels, width * 4, 0);
        pose = landmarks;
        this.measures = measures;
        tone = calibrating ? 2 : below ? 1 : 0;
        InvalidateVisual();
    }

    public void Clear()
    {
        bitmap = null;
        pose = null;
        measures = null;
        tone = 0;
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
        if (pose == null || measures == null) return;
        var link = tone == 2 ? CalLink : tone == 1 ? AmberLink : SageLink;
        var dot = tone == 2 ? CalFill : tone == 1 ? AmberFill : SageFill;
        Point At(Joint p) => new(ActualWidth / 2 - p.X * h, top + p.Y * h);
        void Mark(Joint p) => dc.DrawEllipse(dot, Outline, At(p), 3.4, 3.4);
        void Join(Joint a, Joint b) => dc.DrawLine(link, At(a), At(b));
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
