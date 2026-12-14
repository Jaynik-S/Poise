using System.Windows.Threading;

namespace Plumb;

public partial class Reminder : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(6) };

    internal Reminder(string heading, string cue)
    {
        InitializeComponent();
        Heading.Text = heading;
        Detail.Text = cue;
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 18;
        Top = area.Bottom - Height - 18;
        timer.Tick += (_, _) => Close();
        Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();
}
