using Poise;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class UiChecks
{
    public static void Run(Pose photo, byte[] pixels, bool webcam, bool screenshots)
    {
        Exception? error = null;
        var ui = new Thread(() =>
        {
            try
            {
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
#pragma warning disable WPF0001
                app.ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001
                app.Resources = new ResourceDictionary { Source = new Uri("/Poise;component/Styles.xaml", UriKind.Relative) };
                app.Startup += async (_, _) =>
                {
                    try { await Exercise(app, photo, pixels, webcam, screenshots); }
                    catch (Exception ex) { error = ex; }
                    finally { app.Shutdown(); }
                };
                app.Run();
            }
            catch (Exception ex) { error = ex; }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        if (!ui.Join(TimeSpan.FromSeconds(40))) throw new TimeoutException("UI test timeout");
        if (error != null) throw new Exception("WPF checks failed", error);
    }

    private static async Task Exercise(Application app, Pose photo, byte[] pixels, bool webcam, bool screenshots)
    {
        string folder = Directory.CreateTempSubdirectory("PoiseUI").FullName;
        string path = Path.Join(folder, "test.json");
        var prefs = new Preferences();
        prefs.Current.Camera = new("sample", "Test camera");
        bool startupState = false;
        bool allowStartupWrite = true;
        var window = new MainWindow(prefs, path)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
            ShowInTaskbar = false,
            IsNotificationSuppressed = () => false,
            IsStartupEnabled = () => startupState,
            SetStartupEnabled = enabled =>
            {
                if (!allowStartupWrite) return false;
                startupState = enabled;
                return true;
            }
        };
        window.RefreshStartupState();
        try
        {
            window.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.ProcessFrame(0, photo, pixels, 512, 512);
            Click(window.Capture);
            Check(window.LiveText.Text == "Calibrating" && window.CaptureLabel.Text == "Cancel capture"
                && window.ThresholdTick.Visibility == Visibility.Collapsed, "capture enters calibrating state");
            window.ProcessFrame(0.2, photo, pixels, 512, 512);
            Check(window.Status.Text == "Get ready…" && window.Score.Text == "—", "settle window shows get ready");
            Click(window.Capture);
            Check(window.LiveText.Text == "Live" && window.LiveDot.Fill == (Brush)window.FindResource("Mint")
                && window.CaptureLabel.Text != "Cancel capture"
                && window.ThresholdTick.Visibility == Visibility.Visible, "cancel capture resets live state");
            window.ProcessFrame(0.5, photo, pixels, 512, 512);
            Check(window.LiveText.Text == "Live", "live state stays reset after cancel");
            Click(window.Capture);
            for (int i = 0; i < 25; i++) window.ProcessFrame(1 + 0.2 * i, photo, pixels, 512, 512);
            Check(Preferences.Load(path).Current.Baseline != null && window.Score.Text == "100%"
                && window.ThresholdTick.Visibility == Visibility.Visible, "capture, store and display match");
            Check(window.CurrentTrayIconState == TrayIconState.Normal, "tray icon is normal when on target");
            if (screenshots) Snapshot(window, "dashboard");
            window.TabAlerts.IsChecked = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.AlertsPane.Visibility == Visibility.Visible && window.MonitorPane.Visibility == Visibility.Collapsed, "switch to alerts tab");
            window.Grace.Value = 3;
            window.Threshold.Value = 80;
            Check(prefs.Current.Grace == 3 && prefs.Current.Threshold == 80, "edit sensitivity");
            window.Cooldown.Value = 300;
            Check(prefs.Current.CooldownSeconds == 300 && window.CooldownValue.Text == "5 min"
                && window.ReminderNote.Text.Contains("5 minutes"), "edit reminder cooldown");
            window.Cooldown.Value = 60;
            Check(prefs.Current.CooldownSeconds == 60 && window.ReminderNote.Text == "At most one reminder per minute.",
                "restore default reminder cooldown");
            Toggle(window.StartWithWindows);
            Check(startupState && window.StartWithWindows.IsChecked == true, "enable Start with Windows toggle");
            allowStartupWrite = false;
            Toggle(window.StartWithWindows);
            Check(startupState && window.StartWithWindows.IsChecked == true, "failed startup toggle reverts cleanly");
            allowStartupWrite = true;
            Toggle(window.StartWithWindows);
            Check(!startupState && window.StartWithWindows.IsChecked == false, "disable Start with Windows toggle");
            window.UpdateLayout();
            double testAlertBottom = window.TestAlert.TranslatePoint(new Point(0, window.TestAlert.ActualHeight), window.AlertsPane).Y;
            Check(testAlertBottom <= window.AlertsPane.ActualHeight + 1, "alerts tab fits without clipping");
            if (screenshots) Snapshot(window, "alerts");
            window.TabDesks.IsChecked = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.DesksPane.Visibility == Visibility.Visible && window.AlertsPane.Visibility == Visibility.Collapsed, "switch to desks tab");
            if (screenshots) Snapshot(window, "desks");
            window.TabMonitor.IsChecked = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var h = photo.Head;
            static Joint Down(Joint point) => point with { Y = point.Y + 0.10 };
            var dropped = photo with { Head = new(Down(h.RightEye), Down(h.LeftEye), Down(h.Nose), Down(h.RightMouth), Down(h.LeftMouth)) };
            window.ProcessFrame(6.0, dropped, pixels, 512, 512);
            window.ProcessFrame(6.5, dropped, pixels, 512, 512);
            Check(window.Status.Text.StartsWith("Below target · ") && window.Status.Text.EndsWith("s"), "grace countdown shown in status badge");
            window.Close();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!window.IsVisible, "closing hides the dashboard");

            // DND/fullscreen suppresses live alerts while Test alert still displays.
            window.IsNotificationSuppressed = () => true;
            for (int i = 0; i < 8; i++) window.ProcessFrame(7 + 0.5 * i, dropped, pixels, 512, 512);
            Check(!app.Windows.OfType<Reminder>().Any() && window.CurrentTrayIconState == TrayIconState.BelowTarget,
                "DND suppresses live reminder and tray icon reflects below target");
            Click(window.TestAlert);
            var testAlert = app.Windows.OfType<Reminder>().Single();
            Check(testAlert.IsVisible && !testAlert.IsActive, "test alert still displays during DND");
            testAlert.Close();

            // Recover, pass cooldown, then trigger live reminder and test quick-snooze.
            window.IsNotificationSuppressed = () => false;
            for (int i = 0; i < 6; i++) window.ProcessFrame(12 + 0.5 * i, photo, pixels, 512, 512);
            Check(window.CurrentTrayIconState == TrayIconState.Normal, "tray icon returns to normal after recovery");
            for (int i = 0; i < 8; i++) window.ProcessFrame(80 + 0.5 * i, dropped, pixels, 512, 512);
            var alert = app.Windows.OfType<Reminder>().Single();
            Check(alert.IsVisible && !alert.IsActive && alert.SnoozeButton.Visibility == Visibility.Visible,
                "sustained drift opens a non-activating reminder with quick-snooze");
            if (screenshots) Snapshot(alert, "reminder");
            Click(alert.SnoozeButton);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!app.Windows.OfType<Reminder>().Any() && window.IsSnoozed
                && window.LiveText.Text == "Snoozed" && window.PauseText.Text == "Resume"
                && window.CurrentTrayIconState == TrayIconState.Muted,
                "quick-snooze closes reminder and snoozes monitoring");
            Check(!window.IsVisible, "alert leaves dashboard in tray");
            window.Restore();
            Check(window.IsVisible, "restore");

            // Manual Resume cancels snooze; short timed snooze auto-resumes.
            Click(window.Pause);
            Check(!window.IsSnoozed && !prefs.Paused, "manual resume cancels snooze");
            PressKey(window, Key.D2);
            Check(window.TabAlerts.IsChecked == true, "shortcut 2 switches to alerts");
            PressKey(window, Key.D3);
            Check(window.TabDesks.IsChecked == true, "shortcut 3 switches to desks");
            PressKey(window, Key.D1);
            Check(window.TabMonitor.IsChecked == true, "shortcut 1 switches to monitor");
            PressKey(window, Key.P);
            Check(prefs.Paused, "shortcut P pauses");
            PressKey(window, Key.P);
            Check(!prefs.Paused, "shortcut P resumes");
            window.Snooze(TimeSpan.FromMilliseconds(150));
            Check(window.IsSnoozed && window.CurrentTrayIconState == TrayIconState.Muted, "timed snooze activates");
            for (int i = 0; i < 30 && window.IsSnoozed; i++) await Task.Delay(50);
            Check(!window.IsSnoozed, "timed snooze auto-resumes when expired");

            Click(window.Pause);
            Check(prefs.Paused && !window.Capture.IsEnabled && window.PauseText.Text == "Resume"
                && window.CurrentTrayIconState == TrayIconState.Muted, "pause releases preview");
            if (screenshots) Snapshot(window, "paused");

            Check(window.TraySnoozeMenu.DropDownItems.Count == 3, "tray snooze menu has 3 presets");
            await CheckTrayDesksSwitch(folder);
            if (webcam)
            {
                await CheckDialog(app, window, prefs, screenshots);
                prefs.Current.Notification = false;
                window.Start();
                window.TogglePause();
                for (int i = 0; i < 60 && window.LiveText.Text != "Offline"; i++) await Task.Delay(100);
                Check(window.LiveText.Text == "Offline" && window.Capture.IsEnabled, "unplugged camera offers retry");
                window.TogglePause();
                prefs.Current.Camera = (await CameraDevice.ListAsync()).First();
                window.TogglePause();
                for (int i = 0; i < 60 && window.LiveText.Text != "Live"; i++) await Task.Delay(150);
                Check(window.LiveText.Text == "Live", "real WPF preview started");
                window.ToTray();
                await Task.Delay(1000);
                using var process = Process.GetCurrentProcess();
                var timer = Stopwatch.StartNew();
                var before = process.TotalProcessorTime;
                await Task.Delay(5000);
                process.Refresh();
                double cpu = (process.TotalProcessorTime - before).TotalSeconds / timer.Elapsed.TotalSeconds / Environment.ProcessorCount;
                Console.WriteLine($"Hidden test host: CPU {cpu:P2}, working set {process.WorkingSet64 / 1048576} MiB, private {process.PrivateMemorySize64 / 1048576} MiB");
                Check(window.LiveText.Text == "Live", "live camera while hidden");
                window.TogglePause();
                window.TogglePause();
                for (int i = 0; i < 60 && window.LiveText.Text != "Live"; i++) await Task.Delay(150);
                Check(window.LiveText.Text == "Live", "camera reacquired after pause");
            }
        }
        finally
        {
            await window.Finish();
            window.Close();
            File.Delete(path);
            Directory.Delete(folder);
        }
    }

    private static async Task CheckTrayDesksSwitch(string folder)
    {
        string path = Path.Join(folder, "desks.json");
        var prefs = new Preferences
        {
            Paused = true,
            Profiles =
            [
                new Profile { Name = "Home desk" },
                new Profile { Name = "Standing desk" }
            ],
            ActiveIndex = 0
        };
        var window = new MainWindow(prefs, path)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
            ShowInTaskbar = false,
            IsStartupEnabled = () => false,
            SetStartupEnabled = _ => true
        };
        try
        {
            var items = window.TrayDesksMenu.DropDownItems.Cast<System.Windows.Forms.ToolStripMenuItem>().ToArray();
            Check(items.Length == 2 && items[0].Checked && !items[1].Checked,
                "tray desks menu lists profiles with active checkmark");
            items[1].PerformClick();
            var updated = window.TrayDesksMenu.DropDownItems.Cast<System.Windows.Forms.ToolStripMenuItem>().ToArray();
            Check(prefs.ActiveIndex == 1 && window.ActiveDesk.Text == "Standing desk"
                && !updated[0].Checked && updated[1].Checked,
                "tray desks submenu switches active profile");
        }
        finally
        {
            await window.Finish();
            window.Close();
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static async Task CheckDialog(Application app, MainWindow window, Preferences prefs, bool screenshots)
    {
        var task = app.Dispatcher.InvokeAsync(async () =>
        {
            var dialog = app.Windows.OfType<ProfileDialog>().Single();
            try
            {
                for (int i = 0; i < 50 && !dialog.Save.IsEnabled; i++) await Task.Delay(100);
                Check(dialog.Save.IsEnabled, "camera list in profile dialog");
                dialog.TitleBox.Text = "Second desk";
                if (screenshots) Snapshot(dialog, "profile");
                Click(dialog.Save);
            }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }).Task.Unwrap();
        Click(window.NewProfile);
        await task;
        Check(prefs.Current.Name == "Second desk" && prefs.Current.Camera != null && prefs.Current.Baseline == null,
            "create a second profile");
        window.Profiles.SelectedIndex = 0;
        Check(prefs.Current.Baseline != null && prefs.Current.Threshold == 80, "restore profile and rules");
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS: {name}");
    }

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Toggle(ToggleButton button)
    {
        var peer = new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(button);
        ((System.Windows.Automation.Provider.IToggleProvider)peer).Toggle();
    }

    private static void PressKey(UIElement target, Key key)
    {
        var source = PresentationSource.FromVisual(target)
            ?? throw new InvalidOperationException("No PresentationSource for key event.");
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    private static void Snapshot(Window window, string name)
    {
        window.UpdateLayout();
        var visual = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Join(AppContext.BaseDirectory, name + ".png"));
        encoder.Save(file);
    }
}
