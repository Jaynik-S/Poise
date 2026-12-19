using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Poise;

internal enum TrayIconState
{
    Normal,
    BelowTarget,
    Muted
}

internal sealed class TrayIcons : IDisposable
{
    private const int IconSize = 32;
    private static readonly Uri BaseIconUri = new("pack://application:,,,/Poise;component/Poise.ico", UriKind.Absolute);

    private readonly Icon normal;
    private readonly Icon belowTarget;
    private readonly Icon muted;
    private bool disposed;

    internal TrayIcons()
    {
        using var baseIcon = LoadBaseIcon();
        normal = Render(baseIcon, dimmed: false, dotColor: null);
        belowTarget = Render(baseIcon, dimmed: false, dotColor: System.Drawing.Color.FromArgb(0xD9, 0x9B, 0x66));
        muted = Render(baseIcon, dimmed: true, dotColor: System.Drawing.Color.FromArgb(0x6D, 0x76, 0x72));
    }

    internal Icon Get(TrayIconState state)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return state switch
        {
            TrayIconState.BelowTarget => belowTarget,
            TrayIconState.Muted => muted,
            _ => normal
        };
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        normal.Dispose();
        belowTarget.Dispose();
        muted.Dispose();
    }

    private static Icon LoadBaseIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(BaseIconUri);
            if (resource != null)
            {
                using var stream = resource.Stream;
                return new Icon(stream, IconSize, IconSize);
            }
        }
        catch
        {
            // Fall back to executable icon when pack resources are unavailable.
        }

        if (!string.IsNullOrEmpty(Environment.ProcessPath))
        {
            var extracted = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            if (extracted != null) return extracted;
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    private static Icon Render(Icon baseIcon, bool dimmed, System.Drawing.Color? dotColor)
    {
        using var bitmap = new Bitmap(IconSize, IconSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (dimmed)
            {
                using var source = baseIcon.ToBitmap();
                using var attributes = new ImageAttributes();
                var matrix = new ColorMatrix(
                [
                    [0.30f, 0.30f, 0.30f, 0f, 0f],
                    [0.59f, 0.59f, 0.59f, 0f, 0f],
                    [0.11f, 0.11f, 0.11f, 0f, 0f],
                    [0f,    0f,    0f,    0.50f, 0f],
                    [0f,    0f,    0f,    0f,    1f]
                ]);
                attributes.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(
                    source,
                    new Rectangle(0, 0, IconSize, IconSize),
                    0, 0, source.Width, source.Height,
                    GraphicsUnit.Pixel,
                    attributes);
            }
            else
            {
                g.DrawIcon(baseIcon, new Rectangle(0, 0, IconSize, IconSize));
            }

            if (dotColor is { } color)
            {
                const float outerSize = 12f;
                const float x = IconSize - outerSize - 1f;
                const float y = IconSize - outerSize - 1f;

                using var outlineBrush = new SolidBrush(System.Drawing.Color.FromArgb(0x15, 0x17, 0x16));
                using var dotBrush = new SolidBrush(color);
                g.FillEllipse(outlineBrush, x, y, outerSize, outerSize);
                g.FillEllipse(dotBrush, x + 1.5f, y + 1.5f, outerSize - 3f, outerSize - 3f);
            }
        }

        return CreateIconFromBitmap(bitmap);
    }

    private static Icon CreateIconFromBitmap(Bitmap bitmap)
    {
        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
