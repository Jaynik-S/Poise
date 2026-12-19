using System.Windows.Threading;

namespace Poise;

public partial class Reminder : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly Action? onSnooze;

    internal Reminder(string heading, string cue, Action? onSnooze = null)
    {
        this.onSnooze = onSnooze;
        InitializeComponent();
        Heading.Text = heading;
        Detail.Text = cue;
        if (onSnooze == null) SnoozeButton.Visibility = Visibility.Collapsed;
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 18;
        Top = area.Bottom - Height - 18;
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

    private void Dismiss(object sender, RoutedEventArgs e) => Close();
}
