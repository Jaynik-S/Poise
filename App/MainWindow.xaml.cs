using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Plumb;

public partial class MainWindow : Window
{
    private readonly Preferences prefs;
    private readonly string settingsPath;
    private readonly CameraFeed feed;
    private readonly AlertMonitor monitor = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer retry = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly Forms.NotifyIcon tray = new();
    private readonly Forms.ToolStripMenuItem trayPause = new();
    private Profile Profile => prefs.Current;
    private Calibration? calibration;
    private Reminder? reminder;
    private bool binding = true, started, closing, locked, sleeping, failed, live;
    private double retryHintUntil;

    internal MainWindow(Preferences preferences, string path)
    {
        prefs = preferences;
        settingsPath = path;
        feed = new(Dispatcher);
        InitializeComponent();
        saveTimer.Tick += (_, _) => Save();
        retry.Tick += (_, _) => Restart();
        BindProfile();
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) ToTray(); };
    }

    internal void Start()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Plumb", null, (_, _) => Restore());
        trayPause.Click += (_, _) => TogglePause();
        menu.Items.Add(trayPause);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit Plumb", null, async (_, _) => await QuitAsync());
        tray.ContextMenuStrip = menu;
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Restore(); };
        tray.Text = "Plumb";
        tray.Visible = true;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPower;
        started = true;
        Restart();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is not (SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)) return;
        Dispatcher.InvokeAsync(() => { locked = e.Reason == SessionSwitchReason.SessionLock; Restart(); });
    }

    private void OnPower(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is not (PowerModes.Suspend or PowerModes.Resume)) return;
        Dispatcher.InvokeAsync(() => { sleeping = e.Mode == PowerModes.Suspend; Restart(); });
    }

    internal void Restore()
    {
        if (closing) return;
        bool wasHidden = !IsVisible;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        feed.Preview = true;
        if (wasHidden && (Profile.Baseline == null || failed)) Restart();
    }

    private void OnHide(object sender, RoutedEventArgs e) => ToTray();

    internal void ToTray()
    {
        if (closing) return;
        Hide();
        feed.Preview = false;
        Video.Clear();
        if (calibration != null || Profile.Baseline == null) Restart();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!closing)
        {
            e.Cancel = true;
            Dispatcher.InvokeAsync(ToTray);
        }
        base.OnClosing(e);
    }

    internal Task Finish()
    {
        if (closing) return feed.Stop();
        closing = true;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPower;
        retry.Stop();
        Save();
        reminder?.Close();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
        Video.Clear();
        return feed.Stop();
    }

    private async Task QuitAsync()
    {
        await Task.WhenAny(Finish(), Task.Delay(3000));
        Application.Current.Shutdown();
    }

    private void Save()
    {
        saveTimer.Stop();
        try { prefs.Save(settingsPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Footer.Text = "Can’t save settings. Check folder access.";
            Footer.ToolTip = ex.Message;
        }
    }

    private void BindProfile()
    {
        binding = true;
        Profiles.ItemsSource = null;
        Profiles.ItemsSource = prefs.Profiles;
        Profiles.SelectedIndex = prefs.ActiveIndex;
        Threshold.Value = Profile.Threshold;
        Grace.Value = Profile.Grace;
        Notify.IsChecked = Profile.Notification;
        Sound.IsChecked = Profile.Sound;
        binding = false;
        UpdateRules();
        UpdateBaseline();
    }

    private void UpdateBaseline()
    {
        CameraName.Text = Profile.Camera?.Name ?? "";
        Saved.Text = Profile.Calibrated is { } date
            ? $"Baseline saved {date.LocalDateTime:MMM d 'at' h:mm tt}" : "No baseline saved";
        Footer.Text = Profile.Baseline == null ? "Capture a baseline to monitor in the tray."
            : "Close this window to keep Plumb in the tray.";
        CaptureLabel.Text = Profile.Baseline == null ? "Capture baseline" : "Recalibrate";
        CaptureGlyph.Text = "\uE722";
    }

    private void OnSwitch(object sender, SelectionChangedEventArgs e)
    {
        if (binding || Profiles.SelectedIndex < 0) return;
        prefs.ActiveIndex = Profiles.SelectedIndex;
        ProfileChanged();
    }

    private void OnNew(object sender, RoutedEventArgs e) => Edit(true);
    private void OnEdit(object sender, RoutedEventArgs e) => Edit(false);

    private void Edit(bool create)
    {
        if (new ProfileDialog(prefs, create) { Owner = this }.ShowDialog() == true) ProfileChanged();
    }

    private void ProfileChanged()
    {
        BindProfile();
        Save();
        if (started) Restart();
    }

    private void OnRule(object sender, RoutedEventArgs e)
    {
        if (binding) return;
        Profile.Threshold = (int)Threshold.Value;
        Profile.Grace = (int)Grace.Value;
        Profile.Notification = Notify.IsChecked == true;
        Profile.Sound = Sound.IsChecked == true;
        UpdateRules();
        monitor.Reset();
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void UpdateRules()
    {
        ThresholdValue.Text = $"{Profile.Threshold}%";
        GraceValue.Text = $"{Profile.Grace} sec";
        TestAlert.IsEnabled = Profile.Notification || Profile.Sound;
        ReminderNote.Text = TestAlert.IsEnabled ? "At most one reminder per minute." : "Reminders are off. Scores still update.";
    }

    private void OnTest(object sender, RoutedEventArgs e) => Alert("This is how a posture reminder looks.", true);

    private void Alert(string cue, bool test = false)
    {
        if (Profile.Sound) System.Media.SystemSounds.Asterisk.Play();
        if (!Profile.Notification) return;
        reminder?.Close();
        reminder = new Reminder(test ? "Plumb · Test alert" : "Plumb · Posture check", cue);
        reminder.Closed += (_, _) => reminder = null;
        reminder.Show();
    }

    private void OnPause(object sender, RoutedEventArgs e) => TogglePause();

    internal void TogglePause()
    {
        prefs.Paused = !prefs.Paused;
        Save();
        Restart();
    }

    private void Restart()
    {
        if (closing) return;
        retry.Stop();
        reminder?.Close();
        monitor.Reset();
        calibration = null;
        retryHintUntil = 0;
        live = failed = false;
        UpdateBaseline();
        Video.Clear();
        Coverage.Text = "";
        PauseText.Text = prefs.Paused ? "Resume" : "Pause";
        PauseGlyph.Text = prefs.Paused ? "\uE768" : "\uE769";
        Pause.ToolTip = prefs.Paused ? "Resume camera monitoring" : "Pause monitoring and release the camera";
        trayPause.Text = prefs.Paused ? "Resume monitoring" : "Pause monitoring";
        Capture.IsEnabled = false;
        Placeholder.Visibility = Visibility.Visible;
        LiveDot.Fill = Brushes.LightGray;
        SetGauge(null);
        if (prefs.Paused || locked || sleeping || (!IsVisible && Profile.Baseline == null))
        {
            _ = feed.Stop();
            VideoMessage.Text = "Camera off";
            VideoGlyph.Text = "\uE769";
            LiveText.Text = Status.Text = "Paused";
            Hint.Text = "Resume when you’re ready to continue.";
            TrayStatus(prefs.Paused ? "Paused" : "Inactive");
            return;
        }
        VideoMessage.Text = "Starting camera…";
        VideoGlyph.Text = "\uE714";
        LiveText.Text = Status.Text = "Starting";
        Hint.Text = "Getting your camera ready.";
        TrayStatus("Starting");
        feed.Preview = IsVisible;
        feed.Start(Profile.Camera, device =>
        {
            CameraName.Text = device.Name;
            if (Profile.Camera != device) { Profile.Camera = device; Save(); }
        }, (pose, pixels, width, height) => ProcessFrame(clock.Elapsed.TotalSeconds, pose, pixels, width, height), CameraError);
    }

    private void CameraError(Exception ex)
    {
        live = false;
        failed = true;
        calibration = null;
        monitor.Reset();
        Video.Clear();
        Coverage.Text = "";
        Placeholder.Visibility = Visibility.Visible;
        VideoMessage.Text = "Camera unavailable";
        VideoGlyph.Text = "\uE7BA";
        LiveDot.Fill = Brushes.Orange;
        LiveText.Text = "Offline";
        Status.Text = "Can’t start";
        Hint.Text = ex is UnauthorizedAccessException ? "Allow desktop camera access in Windows privacy settings."
            : "Check your camera or select another in Edit profile.";
        Hint.ToolTip = ex.Message;
        CaptureLabel.Text = "Retry camera";
        CaptureGlyph.Text = "\uE72C";
        Capture.IsEnabled = true;
        SetGauge(null);
        TrayStatus("Camera unavailable");
        retry.Start();
    }

    private void TrayStatus(string text)
    {
        var tip = $"Plumb · {text} · {Profile.Name}";
        if (tray.Text != tip) tray.Text = tip;
    }

    private void OnCapture(object sender, RoutedEventArgs e)
    {
        if (failed) { Restart(); return; }
        if (calibration != null) { calibration = null; UpdateBaseline(); return; }
        monitor.Reset();
        calibration = new Calibration(clock.Elapsed.TotalSeconds);
        CaptureLabel.Text = "Cancel capture";
        CaptureGlyph.Text = "\uE711";
        Status.Text = "Sit comfortably";
        Hint.Text = "Hold your ideal posture for a few seconds.";
    }

    internal void ProcessFrame(double now, Pose? pose, byte[] pixels, int width, int height)
    {
        if (!live)
        {
            live = true;
            Placeholder.Visibility = Visibility.Collapsed;
            LiveText.Text = "Live";
            LiveDot.Fill = Brushes.Aquamarine;
            Capture.IsEnabled = true;
            Hint.ToolTip = null;
        }
        var current = Posture.Measure(pose);
        if (IsVisible)
        {
            Video.Update(pixels, width, height, pose);
            Coverage.Text = current?.Coverage ?? "Waiting for face";
        }
        if (calibration != null)
        {
            var baseline = calibration.Add(now, current);
            if (baseline != null)
            {
                Profile.Baseline = baseline;
                Profile.Calibrated = DateTimeOffset.Now;
                retryHintUntil = 0;
                calibration = null;
                UpdateBaseline();
                Save();
            }
            else if (calibration.Expired(now))
            {
                calibration = null;
                retryHintUntil = now + 5;
                UpdateBaseline();
            }
            else
            {
                SetGauge((int)(calibration.Progress * 100));
                Status.Text = current == null ? "Face the camera" : "Hold steady";
                Hint.Text = current == null ? "Keep your eyes and chin in view." : "Capturing your ideal sitting posture…";
                return;
            }
        }
        var match = current == null ? null : Profile.Baseline?.Compare(current);
        if (current != null && match == null) monitor.Reset();
        var reading = monitor.Update(now, match, Profile.Threshold, Profile.Grace);
        if (reading?.Notify == true) Alert(reading.Cue);
        TrayStatus(reading != null ? $"{reading.Score}% match" : Profile.Baseline == null ? "Set a baseline" : "Waiting for posture");
        if (!IsVisible) return;
        SetGauge(reading?.Score, reading?.Below == true);
        (Status.Text, Hint.Text) = (Profile.Baseline, current, reading) switch
        {
            _ when now < retryHintUntil => ("Try again", "No steady pose found. Keep your face still and well lit."),
            (_, null, _) => ("Move into view", "Keep your face in frame. Shoulders help when visible."),
            (null, _, _) => ("Ready to set up", "Sit in your ideal position, then capture your baseline."),
            (_, _, null) => ("Looking away", "Alerts are on hold until you return to position."),
            (_, _, { Below: true, SecondsLeft: > 0 }) => ("Below target", reading.Cue),
            (_, _, { Below: true }) => ("Posture check", reading.Cue),
            _ => ("On target", "Your posture matches this profile.")
        };
    }

    private void SetGauge(int? value, bool low = false)
    {
        Score.Text = value == null ? "—" : $"{value}%";
        Gauge.Stroke = (Brush)FindResource(low ? "Amber" : calibration == null ? "Mint" : "Accent");
        if (value is null or 0) { Gauge.Data = null; return; }
        var angle = Math.Min(99.99, value.Value) * Math.PI / 50;
        var end = new Point(52 + 48 * Math.Sin(angle), 52 - 48 * Math.Cos(angle));
        var curve = new StreamGeometry();
        using (var g = curve.Open())
        {
            g.BeginFigure(new Point(52, 4), false, false);
            g.ArcTo(end, new Size(48, 48), 0, value > 50, SweepDirection.Clockwise, true, false);
        }
        curve.Freeze();
        Gauge.Data = curve;
    }
}
