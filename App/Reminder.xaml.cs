using System.Windows.Threading;

namespace Poise;

public partial class Reminder : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly Action? onSnooze;

    internal Reminder(string heading, string cue, Rect? avoid = null, Action? onSnooze = null)
    {
        this.onSnooze = onSnooze;
        InitializeComponent();
        Heading.Text = heading;
        Detail.Text = cue;
        if (onSnooze == null) SnoozeButton.Visibility = Visibility.Collapsed;
        var pos = ComputePosition(SystemParameters.WorkArea, Width, Height, avoid);
        Left = pos.X;
        Top = pos.Y;
        timer.Tick += (_, _) => Close();
        Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    private void OnSnooze(object sender, RoutedEventArgs e)
    {
        timer.Stop();
        onSnooze?.Invoke();
        Close();
    }

    internal static Point ComputePosition(Rect area, double width, double height, Rect? avoid = null)
    {
        double left = area.Right - width - 18;
        double top = area.Bottom - height - 18;

        if (avoid is Rect owner && new Rect(left, top, width, height).IntersectsWith(owner))
        {
            double maxLeft = Math.Max(area.Left + 12, area.Right - width - 12);
            double maxTop = Math.Max(area.Top + 12, area.Bottom - height - 12);
            double aboveTop = owner.Top - height - 12;
            double leftOfOwner = owner.Left - width - 12;
            double rightOfOwner = owner.Right + 12;

            if (aboveTop >= area.Top + 12)
            {
                top = aboveTop;
                left = Math.Clamp(left, area.Left + 12, maxLeft);
            }
            else if (leftOfOwner >= area.Left + 12)
            {
                left = leftOfOwner;
                top = Math.Clamp(top, area.Top + 12, maxTop);
            }
            else if (rightOfOwner + width <= area.Right - 12)
            {
                left = rightOfOwner;
                top = Math.Clamp(top, area.Top + 12, maxTop);
            }
            else
            {
                left = Math.Clamp(left, area.Left + 12, maxLeft);
                top = Math.Clamp(top, area.Top + 12, maxTop);
            }
        }

        return new Point(left, top);
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();
}
