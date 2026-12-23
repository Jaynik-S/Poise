using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Poise;

public partial class MainWindow : Window
{
    private readonly Preferences prefs;
    private readonly string settingsPath;
    private readonly CameraFeed feed;
    private readonly AlertMonitor monitor = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer retry = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer snoozeTimer = new();
    private readonly Forms.NotifyIcon tray = new();
    private readonly Forms.ToolStripMenuItem trayPause = new();
    private readonly Forms.ToolStripMenuItem traySnooze = new("Snooze");
    private readonly Forms.ToolStripMenuItem trayDesks = new("Desks");
    private TrayIcons? trayIcons;
    private Profile Profile => prefs.Current;
    private Calibration? calibration;
    private Reminder? reminder;
    private DateTimeOffset? snoozeUntil;
    private bool binding = true, started, closing, locked, sleeping, failed, live, hasCustomPosition;
    private double retryHintUntil;
    private int? lastMeterValue;

    internal Func<bool> IsNotificationSuppressed { get; set; } = UserNotificationState.IsSuppressed;
    internal Func<bool> IsStartupEnabled { get; set; } = StartupRegistration.IsEnabled;
    internal Func<bool, bool> SetStartupEnabled { get; set; } = static enabled => StartupRegistration.SetEnabled(enabled);
    internal bool IsSnoozed => snoozeUntil is { } until && until > DateTimeOffset.Now;
    internal TrayIconState CurrentTrayIconState { get; private set; }
    internal Forms.ToolStripMenuItem TraySnoozeMenu => traySnooze;
    internal Forms.ToolStripMenuItem TrayDesksMenu => trayDesks;

    internal MainWindow(Preferences preferences, string path)
    {
        prefs = preferences;
        settingsPath = path;
        feed = new(Dispatcher);
        InitializeComponent();
        saveTimer.Tick += (_, _) => Save();
        retry.Tick += (_, _) => Restart();
        snoozeTimer.Tick += (_, _) => OnSnoozeTick();
        traySnooze.DropDownItems.Add("15 minutes", null, (_, _) => Snooze(TimeSpan.FromMinutes(15)));
        traySnooze.DropDownItems.Add("30 minutes", null, (_, _) => Snooze(TimeSpan.FromMinutes(30)));
        traySnooze.DropDownItems.Add("1 hour", null, (_, _) => Snooze(TimeSpan.FromHours(1)));
        trayDesks.DropDownOpening += (_, _) => UpdateTrayDesks();
        BindProfile();
        Loaded += (_, _) =>
        {
            if (WindowStartupLocation != WindowStartupLocation.Manual && !hasCustomPosition)
                PositionNearTray();
            UpdateThresholdTick();
            UpdateMeterWidth();
        };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) ToTray(); };
    }

    private void PositionNearTray()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 16;
        Top = area.Bottom - Height - 16;
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        hasCustomPosition = true;
        DragMove();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            ToTray();
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (IsTextInput(e.OriginalSource) || IsTextInput(Keyboard.FocusedElement)) return;

        switch (e.Key)
        {
            case Key.P:
                e.Handled = true;
                TogglePause();
                break;
            case Key.D1 or Key.NumPad1:
                e.Handled = true;
                TabMonitor.IsChecked = true;
                break;
            case Key.D2 or Key.NumPad2:
                e.Handled = true;
                TabAlerts.IsChecked = true;
                break;
            case Key.D3 or Key.NumPad3:
                e.Handled = true;
                TabDesks.IsChecked = true;
                break;
        }
    }

    private static bool IsTextInput(object? element) =>
        element is System.Windows.Controls.Primitives.TextBoxBase or PasswordBox;

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (MonitorPane == null || AlertsPane == null || DesksPane == null) return;
        MonitorPane.Visibility = TabMonitor.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AlertsPane.Visibility = TabAlerts.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DesksPane.Visibility = TabDesks.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void Start()
    {
        trayIcons ??= new TrayIcons();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Poise", null, (_, _) => Restore());
        trayPause.Click += (_, _) => TogglePause();
        menu.Items.Add(trayPause);
        menu.Items.Add(traySnooze);
        menu.Items.Add(trayDesks);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit Poise", null, async (_, _) => await QuitAsync());
        UpdateTrayDesks();
        tray.ContextMenuStrip = menu;
        SetTrayIcon(TrayIconState.Normal);
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Restore(); };
        tray.Text = "Poise";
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

    internal static bool IsRectVisible(Rect windowRect, Rect virtualScreen, double minVisible = 60)
    {
        if (windowRect.IsEmpty || virtualScreen.IsEmpty
            || double.IsNaN(windowRect.Left) || double.IsNaN(windowRect.Top)
            || double.IsNaN(windowRect.Width) || double.IsNaN(windowRect.Height)
            || windowRect.Width <= 0 || windowRect.Height <= 0)
            return false;
        var intersection = Rect.Intersect(windowRect, virtualScreen);
        return !intersection.IsEmpty && intersection.Width >= minVisible && intersection.Height >= minVisible;
    }

    internal void Restore()
    {
        if (closing) return;
        bool wasHidden = !IsVisible;
        if (hasCustomPosition)
        {
            var bounds = new Rect(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
            var virtualScreen = new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
            if (!IsRectVisible(bounds, virtualScreen))
            {
                hasCustomPosition = false;
                PositionNearTray();
            }
        }
        else if (WindowStartupLocation != WindowStartupLocation.Manual)
        {
            PositionNearTray();
        }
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
        if (closing) return feed.DisposeAsync().AsTask();
        closing = true;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPower;
        retry.Stop();
        snoozeTimer.Stop();
        snoozeUntil = null;
        Save();
        reminder?.Close();
        tray.Visible = false;
        tray.Icon = null;
        trayIcons?.Dispose();
        trayIcons = null;
        tray.ContextMenuStrip?.Dispose();
        trayPause.Dispose();
        traySnooze.Dispose();
        trayDesks.Dispose();
        tray.Dispose();
        Video.Clear();
        return feed.DisposeAsync().AsTask();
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
            Footer.Text = "Can’t save settings";
            Footer.ToolTip = ex.Message;
        }
    }

    internal void RefreshStartupState()
    {
        binding = true;
        StartWithWindows.IsChecked = IsStartupEnabled();
        binding = false;
    }

    private void BindProfile()
    {
        binding = true;
        Profiles.ItemsSource = null;
        Profiles.ItemsSource = prefs.Profiles;
        Profiles.SelectedIndex = prefs.ActiveIndex;
        ActiveDesk.Text = Profile.Name;
        Threshold.Value = Profile.Threshold;
        Grace.Value = Profile.Grace;
        Cooldown.Value = Profile.CooldownSeconds;
        Notify.IsChecked = Profile.Notification;
        Sound.IsChecked = Profile.Sound;
        StartWithWindows.IsChecked = IsStartupEnabled();
        binding = false;
        UpdateRules();
        UpdateBaseline(refreshProfiles: false);
        UpdateTrayDesks();
    }

    private void UpdateTrayDesks()
    {
        var old = trayDesks.DropDownItems.Cast<Forms.ToolStripItem>().ToArray();
        trayDesks.DropDownItems.Clear();
        foreach (var item in old) item.Dispose();

        for (int i = 0; i < prefs.Profiles.Count; i++)
        {
            int index = i;
            var item = new Forms.ToolStripMenuItem(prefs.Profiles[i].Name)
            {
                Checked = i == prefs.ActiveIndex
            };
            item.Click += (_, _) =>
            {
                if (prefs.ActiveIndex == index) return;
                prefs.ActiveIndex = index;
                ProfileChanged();
            };
            trayDesks.DropDownItems.Add(item);
        }
    }

    internal static string FormatBaseline(DateTimeOffset? calibrated, DateTime today) =>
        calibrated is { } date
            ? date.LocalDateTime.Date == today.Date
                ? $"Baseline {date.LocalDateTime:h:mm tt}"
                : $"Baseline {date.LocalDateTime:MMM d}"
            : "No baseline";

    private void UpdateBaseline(bool refreshProfiles = true)
    {
        ActiveDesk.Text = Profile.Name;
        CameraName.Text = Profile.Camera?.Name ?? "";
        Saved.Text = FormatBaseline(Profile.Calibrated, DateTime.Today);
        Footer.Text = Profile.Baseline == null ? "Set a baseline" : "Tray ready";
        CaptureLabel.Text = Profile.Baseline == null ? "Capture baseline" : "Recalibrate";
        CaptureGlyph.Text = "\uE722";
        UpdateThresholdTick();
        if (refreshProfiles) RefreshProfiles();
    }

    private void RefreshProfiles()
    {

        binding = true;
        Profiles.Items.Refresh();
        Profiles.SelectedIndex = prefs.ActiveIndex;
        binding = false;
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
        if (new ProfileDialog(prefs, create) { Owner = this }.ShowDialog() == true)
        {
            if (create) TabMonitor.IsChecked = true;
            ProfileChanged();
        }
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
        Profile.CooldownSeconds = (int)Cooldown.Value;
        Profile.Notification = Notify.IsChecked == true;
        Profile.Sound = Sound.IsChecked == true;
        UpdateRules();
        monitor.Reset();
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void OnStartupToggle(object sender, RoutedEventArgs e)
    {
        if (binding) return;
        bool desired = StartWithWindows.IsChecked == true;
        if (!SetStartupEnabled(desired))
        {
            binding = true;
            StartWithWindows.IsChecked = !desired;
            binding = false;
            Footer.Text = "Can’t update startup";
        }
        else
        {
            Footer.Text = Profile.Baseline == null ? "Set a baseline" : "Tray ready";
        }
    }

    private void UpdateRules()
    {
        ThresholdValue.Text = $"{Profile.Threshold}%";
        GraceValue.Text = $"{Profile.Grace} sec";
        CooldownValue.Text = Profile.CooldownSeconds % 60 == 0
            ? $"{Profile.CooldownSeconds / 60} min"
            : Profile.CooldownSeconds >= 60
                ? $"{Profile.CooldownSeconds / 60}m {Profile.CooldownSeconds % 60}s"
                : $"{Profile.CooldownSeconds} sec";
        TestAlert.IsEnabled = Profile.Notification || Profile.Sound;
        ReminderNote.Text = !TestAlert.IsEnabled
            ? "Reminders are off. Scores still update."
            : Profile.CooldownSeconds == 60
                ? "At most one reminder per minute."
                : Profile.CooldownSeconds % 60 == 0
                    ? $"At most one reminder every {Profile.CooldownSeconds / 60} minutes."
                    : $"At most one reminder every {Profile.CooldownSeconds} seconds.";
        UpdateThresholdTick();
    }

    private void OnTest(object sender, RoutedEventArgs e) => Alert("This is how a posture reminder looks.", true);

    private void Alert(string cue, bool test = false)
    {
        if (!test && IsNotificationSuppressed()) return;
        if (Profile.Sound) System.Media.SystemSounds.Asterisk.Play();
        if (!Profile.Notification) return;
        reminder?.Close();
        Rect? avoid = IsVisible
            ? new Rect(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height)
            : null;
        reminder = new Reminder(
            test ? "Poise · Test alert" : "Poise · Gentle check",
            cue, avoid,
            onSnooze: test ? static () => { } : () => Snooze(TimeSpan.FromMinutes(15)));
        reminder.Closed += (_, _) => reminder = null;
        reminder.Show();
    }

    private void OnPause(object sender, RoutedEventArgs e) => TogglePause();

    internal void Snooze(TimeSpan duration)
    {
        if (closing || duration <= TimeSpan.Zero) return;
        if (prefs.Paused)
        {
            prefs.Paused = false;
            Save();
        }
        snoozeUntil = DateTimeOffset.Now + duration;
        snoozeTimer.Stop();
        snoozeTimer.Interval = duration < TimeSpan.FromSeconds(15) ? duration : TimeSpan.FromSeconds(15);
        snoozeTimer.Start();
        Restart();
    }

    internal void CancelSnooze(bool restart = true)
    {
        snoozeTimer.Stop();
        snoozeUntil = null;
        if (restart && !closing) Restart();
    }

    private void OnSnoozeTick()
    {
        if (closing) return;
        if (snoozeUntil is not { } until)
        {
            snoozeTimer.Stop();
            return;
        }

        var remaining = until - DateTimeOffset.Now;
        if (remaining <= TimeSpan.Zero)
        {
            snoozeTimer.Stop();
            snoozeUntil = null;
            Restart();
            return;
        }

        snoozeTimer.Interval = remaining < TimeSpan.FromSeconds(15) ? remaining : TimeSpan.FromSeconds(15);
        var left = FormatSnoozeRemaining();
        Hint.Text = $"Snoozed · {left} left. Monitoring resumes automatically.";
        TrayStatus($"Snoozed ({left})");
    }

    private string FormatSnoozeRemaining()
    {
        if (snoozeUntil is not { } until) return "0m";
        var remaining = until - DateTimeOffset.Now;
        if (remaining <= TimeSpan.Zero) return "<1m";
        if (remaining.TotalSeconds < 60)
            return $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds))}s";
        int totalMinutes = (int)Math.Ceiling(remaining.TotalMinutes);
        if (totalMinutes >= 60)
        {
            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return minutes == 0 ? $"{hours}h" : $"{hours}h {minutes}m";
        }
        return $"{totalMinutes}m";
    }

    internal void TogglePause()
    {
        if (IsSnoozed)
        {
            snoozeUntil = null;
            snoozeTimer.Stop();
            prefs.Paused = false;
            Save();
            Restart();
            return;
        }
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
        SetCoverage("");
        Capture.IsEnabled = false;
        Placeholder.Visibility = Visibility.Visible;
        LiveDot.Fill = (Brush)FindResource("Subtle");
        SetMeter(null);
        if (!IsSnoozed && snoozeUntil != null)
        {
            snoozeTimer.Stop();
            snoozeUntil = null;
        }
        if (IsSnoozed)
        {
            _ = feed.Stop();
            PauseText.Text = "Resume";
            PauseGlyph.Text = "\uE768";
            Pause.ToolTip = "Resume camera monitoring";
            trayPause.Text = "Resume monitoring";
            VideoMessage.Text = "Camera released";
            VideoGlyph.Text = "\uE769";
            LiveText.Text = "Snoozed";
            SetStatus("Snoozed", "Well", "Muted");
            var left = FormatSnoozeRemaining();
            Hint.Text = $"Snoozed · {left} left. Monitoring resumes automatically.";
            TrayStatus($"Snoozed ({left})");
            SetTrayIcon(TrayIconState.Muted);
            return;
        }
        PauseText.Text = prefs.Paused ? "Resume" : "Pause";
        PauseGlyph.Text = prefs.Paused ? "\uE768" : "\uE769";
        Pause.ToolTip = prefs.Paused ? "Resume camera monitoring" : "Pause monitoring and release the camera";
        trayPause.Text = prefs.Paused ? "Resume monitoring" : "Pause monitoring";
        if (prefs.Paused || locked || sleeping || (!IsVisible && Profile.Baseline == null))
        {
            _ = feed.Stop();
            VideoMessage.Text = "Camera released";
            VideoGlyph.Text = "\uE769";
            LiveText.Text = "Paused";
            SetStatus("Paused", "Well", "Muted");
            Hint.Text = "Resume when you’re ready to continue.";
            TrayStatus(prefs.Paused ? "Paused" : "Inactive");
            SetTrayIcon(TrayIconState.Muted);
            return;
        }
        VideoMessage.Text = "Starting camera…";
        VideoGlyph.Text = "\uE714";
        LiveText.Text = "Starting";
        SetStatus("Starting", "Well", "Muted");
        Hint.Text = "Getting your camera ready.";
        TrayStatus("Starting");
        SetTrayIcon(TrayIconState.Normal);
        feed.Preview = IsVisible;
        feed.Start(Profile.Camera, device =>
        {
            CameraName.Text = device.Name;
            if (Profile.Camera != device) { Profile.Camera = device; RefreshProfiles(); Save(); }
        }, (pose, pixels, width, height) => ProcessFrame(clock.Elapsed.TotalSeconds, pose, pixels, width, height), CameraError);
    }

    private void CameraError(Exception ex)
    {
        live = false;
        failed = true;
        calibration = null;
        monitor.Reset();
        Video.Clear();
        SetCoverage("");
        Placeholder.Visibility = Visibility.Visible;
        VideoMessage.Text = "Camera unavailable";
        VideoGlyph.Text = "\uE7BA";
        LiveDot.Fill = (Brush)FindResource("Amber");
        LiveText.Text = "Offline";
        SetStatus("Can’t start", "AmberSoft", "Amber");
        Hint.Text = ex is UnauthorizedAccessException ? "Allow desktop camera access in Windows privacy settings."
            : "Check your camera or select another in Desks.";
        Hint.ToolTip = ex.Message;
        CaptureLabel.Text = "Retry camera";
        CaptureGlyph.Text = "\uE72C";
        Capture.IsEnabled = true;
        SetMeter(null);
        UpdateThresholdTick();
        TrayStatus("Camera unavailable");
        SetTrayIcon(TrayIconState.Muted);
        retry.Start();
    }

    private void TrayStatus(string text)
    {
        var tip = $"Poise · {text} · {Profile.Name}";
        if (tip.Length > 63) tip = tip[..62] + "…";
        if (tray.Text != tip) tray.Text = tip;
    }

    private void SetTrayIcon(TrayIconState state)
    {
        CurrentTrayIconState = state;
        if (trayIcons == null) return;
        var icon = trayIcons.Get(state);
        if (!ReferenceEquals(tray.Icon, icon)) tray.Icon = icon;
    }

    private void OnCapture(object sender, RoutedEventArgs e)
    {
        if (failed) { Restart(); return; }
        if (calibration != null)
        {
            calibration = null;
            LiveText.Text = "Live";
            LiveDot.Fill = (Brush)FindResource("Mint");
            SetMeter(null);
            if (Profile.Baseline == null)
            {
                SetStatus("Ready to set up", "Well", "Muted");
                Hint.Text = "Sit in your ideal position, then capture your baseline.";
            }
            else
            {
                SetStatus("On target", "MintSoft", "Mint");
                Hint.Text = "Your posture matches this profile.";
            }
            UpdateBaseline();
            return;
        }
        monitor.Reset();
        calibration = new Calibration(clock.Elapsed.TotalSeconds);
        UpdateThresholdTick();
        SetMeter(null);
        CaptureLabel.Text = "Cancel capture";
        CaptureGlyph.Text = "\uE711";
        LiveText.Text = "Calibrating";
        LiveDot.Fill = (Brush)FindResource("Calibrating");
        SetStatus("Sit comfortably", "CalibratingSoft", "Calibrating");
        Hint.Text = "Hold your ideal posture for a few seconds.";
    }

    internal void ProcessFrame(double now, Pose? pose, byte[] pixels, int width, int height)
    {
        if (!live)
        {
            live = true;
            Placeholder.Visibility = Visibility.Collapsed;
            LiveText.Text = "Live";
            LiveDot.Fill = (Brush)FindResource("Mint");
            Capture.IsEnabled = true;
            Hint.ToolTip = null;
        }
        var current = Posture.Measure(pose);
        if (calibration != null)
        {
            if (IsVisible)
            {
                Video.Update(pixels, width, height, pose, current, below: false, calibrating: true);
                SetCoverage(current?.Coverage ?? "Waiting for face");
            }
            var baseline = calibration.Add(now, current);
            if (baseline != null)
            {
                Profile.Baseline = baseline;
                Profile.Calibrated = DateTimeOffset.Now;
                retryHintUntil = 0;
                calibration = null;
                LiveText.Text = "Live";
                LiveDot.Fill = (Brush)FindResource("Mint");
                UpdateBaseline();
                Save();
            }
            else if (calibration.Expired(now))
            {
                calibration = null;
                retryHintUntil = now + 5;
                LiveText.Text = "Live";
                LiveDot.Fill = (Brush)FindResource("Mint");
                UpdateBaseline();
            }
            else if (calibration.Settling(now))
            {
                SetMeter(null);
                SetStatus(current == null ? "Face the camera" : "Get ready…", "CalibratingSoft", "Calibrating");
                Hint.Text = current == null ? "Keep your eyes and chin in view." : "Get ready… hold your ideal sitting posture.";
                return;
            }
            else
            {
                SetMeter((int)(calibration.Progress * 100));
                SetStatus(current == null ? "Face the camera" : "Hold steady", "CalibratingSoft", "Calibrating");
                Hint.Text = current == null ? "Keep your eyes and chin in view." : "Capturing your ideal sitting posture…";
                return;
            }
        }

        var match = current == null ? null : Profile.Baseline?.Compare(current);
        if (current != null && match == null) monitor.Reset();
        var reading = monitor.Update(now, match, Profile.Threshold, Profile.Grace, Profile.CooldownSeconds);
        if (reading?.Notify == true) Alert(reading.Cue);
        SetTrayIcon(reading?.Below == true ? TrayIconState.BelowTarget : TrayIconState.Normal);
        TrayStatus(reading != null ? $"{reading.Score}% match" : Profile.Baseline == null ? "Set a baseline" : "Waiting for posture");
        if (!IsVisible) return;

        bool low = reading?.Below == true;
        Video.Update(pixels, width, height, pose, current, below: low, calibrating: false);
        SetCoverage(current?.Coverage ?? "Waiting for face");
        LiveDot.Fill = (Brush)FindResource(low ? "Amber" : "Mint");
        SetMeter(reading?.Score, low);

        (string label, string bgKey, string fgKey, string hint) = (Profile.Baseline, current, reading) switch
        {
            _ when now < retryHintUntil => ("Try again", "AmberSoft", "Amber", "No steady pose found. Keep your face still and well lit."),
            (_, null, _) => ("Move into view", "Well", "Muted", "Keep your face in frame. Shoulders help when visible."),
            (null, _, _) => ("Ready to set up", "Well", "Muted", "Sit in your ideal position, then capture your baseline."),
            (_, _, null) => ("Looking away", "Well", "Muted", "Alerts are on hold until you return to position."),
            (_, _, { Below: true, SecondsLeft: > 0 }) => ($"Below target · {(int)Math.Ceiling(reading.SecondsLeft)}s", "AmberSoft", "Amber", reading.Cue),
            (_, _, { Below: true }) => ("Gentle check", "AmberSoft", "Amber", reading.Cue),
            _ => ("On target", "MintSoft", "Mint", "Your posture matches this profile.")
        };
        SetStatus(label, bgKey, fgKey);
        Hint.Text = hint;
    }

    private void SetStatus(string label, string bgKey, string fgKey)
    {
        Status.Text = label;
        StatusBadge.Background = (Brush)FindResource(bgKey);
        Status.Foreground = (Brush)FindResource(fgKey);
    }

    private void SetCoverage(string text)
    {
        Coverage.Text = text;
        CoveragePill.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetMeter(int? value, bool low = false)
    {
        lastMeterValue = value;
        Score.Text = value == null ? "—" : $"{value}%";
        MeterFill.Background = (Brush)FindResource(low ? "Amber" : calibration == null ? "Mint" : "Calibrating");
        UpdateMeterWidth();
    }

    private void OnPreviewResized(object sender, SizeChangedEventArgs e)
    {
        PreviewClip.Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height);
    }

    private void OnMeterResized(object sender, SizeChangedEventArgs e)
    {
        UpdateThresholdTick();
        UpdateMeterWidth();
    }

    private void UpdateMeterWidth()
    {
        double trackWidth = MeterTrack.ActualWidth;
        if (trackWidth <= 0) return;
        MeterFill.Width = lastMeterValue is int v ? Math.Clamp(v, 0, 100) / 100.0 * trackWidth : 0;
    }

    private void UpdateThresholdTick()
    {
        ThresholdTick.Visibility = calibration == null ? Visibility.Visible : Visibility.Collapsed;
        double trackWidth = MeterTrack.ActualWidth;
        if (trackWidth <= 0) return;
        double left = Math.Clamp(Profile.Threshold, 0, 100) / 100.0 * trackWidth - 1;
        ThresholdTick.Margin = new Thickness(Math.Max(0, left), 0, 0, 0);
    }
}
