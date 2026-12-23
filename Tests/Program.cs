using Poise;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

Pose? person;
byte[] pixels;
using (var model = new PoseEstimator())
{
    var photo = new BitmapImage(new Uri(Path.Join(AppContext.BaseDirectory, "astronaut.png")));
    var image = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
    pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
    var blank = model.Estimate(pixels, image.PixelWidth, image.PixelHeight);
    image.CopyPixels(pixels, image.PixelWidth * 4, 0);
    person = model.Estimate(pixels, image.PixelWidth, image.PixelHeight);
    Check(person is not null && person.LeftShoulder.Seen && person.RightShoulder.Seen && blank is null, "photo and empty frame");
    var close = new CroppedBitmap(image, new System.Windows.Int32Rect(75, 15, 300, 200));
    var closePixels = new byte[300 * 200 * 4];
    close.CopyPixels(closePixels, 300 * 4, 0);
    Check(model.Estimate(closePixels, 300, 200)?.Head.Valid == true, "tight face crop");
    Check(Posture.Measure(person)?.ShoulderSlope != null && Posture.Measure(blank) == null, "landmarks to measurements");
    Check(Posture.Measure(model.Estimate(closePixels, 300, 200))?.Coverage == "Head only", "cropped shoulders ignored");
    TestScoring();
    TestAlerts();
    TestProfiles();
    TestStartupHelpers();
    TestUserNotificationState();
    TestTrayIcons();
    await TestCameraFeedLifecycle();
    TestQuickWins();
    var sw = Stopwatch.StartNew();
    for (int i = 0; i < 30; i++) model.Estimate(pixels, image.PixelWidth, image.PixelHeight);
    Console.WriteLine($"Average inference: {sw.Elapsed.TotalMilliseconds / 30:F1} ms");
    if (args.Contains("--camera"))
    {
        var devices = await CameraDevice.ListAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        for (int run = 0; run < 2; run++)
        {
            await using var camera = new Camera();
            await camera.OpenAsync(devices.First(), timeout.Token);
            int frames = 0, face = 0, shoulders = 0;
            var clock = Stopwatch.StartNew();
            var calibration = new Calibration(0);
            Posture? liveBaseline = null;
            for (int i = 0; i < (run == 0 ? 23 : 12); i++)
            {
                await Task.Delay(200, timeout.Token);
                if (!camera.TryRead()) continue;
                var pose = model.Estimate(camera.Pixels, camera.Width, camera.Height);
                liveBaseline ??= calibration.Add(clock.Elapsed.TotalSeconds, Posture.Measure(pose));
                frames++;
                if (pose != null) face++;
                if (pose != null && pose.LeftShoulder.Seen && pose.RightShoulder.Seen) shoulders++;
            }
            Console.WriteLine($"{devices[0].Name}: {camera.Width}x{camera.Height}, {frames} frames, {face} faces, {shoulders} shoulder pairs");
            if (run == 0) Console.WriteLine(liveBaseline == null ? "No stable live pose during probe" : $"Live baseline in memory: {liveBaseline.Coverage}");
            Check(frames >= 6, "camera open, read and release");
        }
    }
}
if (args.Contains("--ui"))
{
    UiChecks.Run(person!, pixels, args.Contains("--camera"), args.Contains("--screenshots"));
}
static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + label);
    Console.WriteLine("PASS: " + label);
}

static void TestScoring()
{
    static Joint J(double x, double y) => new(x, y, 0.8);
    var face = new Face(J(-0.04, 0.24), J(0.04, 0.24), J(0, 0.28), J(-0.03, 0.32), J(0.03, 0.32));
    var pose = new Pose(face, J(0.19, 0.46), J(-0.19, 0.46), J(0.13, 0.86), J(-0.13, 0.86));
    var reference = Posture.Measure(pose)!;
    var partial = Posture.Measure(pose with { LeftShoulder = new(0, 0.2, 0.1) })!;
    var head = Posture.Measure(new(face))!;
    Check(reference.TrunkLean == 0 && reference.Compare(reference)?.Score == 100, "full baseline");
    Check(partial.RightGap != null && partial.ShoulderSlope == null && reference.Compare(partial)?.Score == 100, "one shoulder");
    Check(reference.Compare(head)?.Score == 100 && head.Compare(reference)?.Score == 100, "optional features");
    Check(reference.Compare(head with { EyeY = 0.3 })?.Score < 75, "slump with only face visible");
    Check(reference.Compare(reference with { Span = 0.102 })?.Score < 75, "moving closer");
    Check(reference.Compare(reference with { Pitch = 0.72 })?.Score < 75, "chin angle");
    Check(reference.Compare(reference with { TrunkLean = 0.25 })?.Score < 75, "torso lean");
    Check(reference.Compare(reference with { ShoulderSlope = 0.22 })?.Score < 75, "shoulder tilt");
    Check(reference.Compare(reference with { Turn = 0.5 }) == null, "looking away");
    var capture = new Calibration(0);
    Check(capture.Settling(0.5) && !capture.Settling(1.0), "calibration settle window");
    Posture? baseline = null;
    for (int i = 0; i < 20; i++)
        baseline ??= capture.Add(i * 0.2, i == 9 ? head with { EyeY = 0.53 } : reference);
    Check(baseline == reference, "steady median despite one outlier");
    capture = new Calibration(0);
    for (int i = 0; i < 70; i++)
        baseline = capture.Add(i * 0.2, i % 2 == 0 ? reference : head with { EyeY = 0.53 });
    Check(capture.Expired(14) && baseline == null, "reject moving calibration");
}

static void TestAlerts()
{
    var monitor = new AlertMonitor();
    bool Tick(double t, int? score = 60) => monitor.Update(t, score == null ? null : new(score.Value, "cue"), 75, 3)?.Notify == true;
    Check(!Tick(0) && !Tick(1) && !Tick(2, 100) && !Tick(3), "brief reach");
    Check(!Tick(4, null) && !Tick(5) && !Tick(6) && !Tick(7) && Tick(8), "continuous grace after absence");
    Check(Enumerable.Range(9, 70).All(i => !Tick(i)), "one notification per episode");
    for (int i = 79; i <= 84; i++) Tick(i, 100);
    Check(Enumerable.Range(85, 8).Count(i => Tick(i)) == 1, "rearm after recovery");
    monitor.Reset();
    Check(Enumerable.Range(93, 10).All(i => !Tick(i)), "cooldown survives resets");
    monitor = new();
    Check(!Tick(0) && !Tick(1) && !Tick(10) && !Tick(11) && !Tick(12), "camera stall breaks debounce");
    Check(monitor.Update(13, new(60, "cue"), 50, 3)?.Below == false, "sensitivity threshold");
    monitor = new();
    Check(!Tick(0, 5) && !Tick(1, 5) && !Tick(2, 5) && !Tick(3, 100), "no reminder after straightening");
    monitor = new();
    Check(!Tick(0) && !Tick(1) && !Tick(1.5, null) && !Tick(2) && !Tick(3) && Tick(4),
        "brief dropout freezes grace without losing confirmed drift");

    monitor = new();
    bool TickCooldown(double t, int? score = 60) =>
        monitor.Update(t, score == null ? null : new(score.Value, "cue"), 75, 3, 180)?.Notify == true;
    Check(!TickCooldown(0) && !TickCooldown(1) && !TickCooldown(2) && TickCooldown(3), "initial alert with custom cooldown");
    for (int i = 4; i <= 9; i++) TickCooldown(i, 100);
    Check(!TickCooldown(65) && !TickCooldown(66) && !TickCooldown(67) && !TickCooldown(68) && !TickCooldown(69),
        "custom cooldown suppresses reminder after 60s");
    for (int i = 70; i <= 75; i++) TickCooldown(i, 100);
    Check(!TickCooldown(180) && !TickCooldown(181) && !TickCooldown(182) && TickCooldown(183),
        "custom cooldown allows reminder once elapsed");
}

static void TestProfiles()
{
    var folder = Directory.CreateTempSubdirectory("PoiseTests").FullName;
    string path = Path.Join(folder, "settings.json");
    try
    {
        var prefs = Preferences.Load(path);
        Check(prefs.Current.CooldownSeconds == 60, "default cooldown is 60 seconds");
        prefs.Save(path);
        prefs.Profiles.Add(new()
        {
            Name = "Side",
            Camera = new("id", "USB"),
            Threshold = 85,
            CooldownSeconds = 300,
            Sound = true,
            Baseline = new(0.3, 0.08, 0, 0.4, 0, null, null, null, null, null)
        });
        prefs.ActiveIndex = 1;
        prefs.Save(path);
        var saved = Preferences.Load(path);
        Check(saved.Current.Name == "Side" && saved.Current.Baseline == prefs.Current.Baseline
            && saved.Current.Threshold == 85 && saved.Current.CooldownSeconds == 300 && saved.Current.Sound
            && saved.Current.Camera?.Id == "id" && saved.Profiles[0].Baseline == null,
            "independent camera profiles and atomic replacement");

        // Backward compatibility: legacy profiles.json without CooldownSeconds loads cleanly with default 60s.
        File.WriteAllText(path, """{"Profiles":[{"Name":"Legacy","Threshold":75,"Grace":8,"Notification":true,"Sound":false}],"ActiveIndex":0,"Paused":false}""");
        var legacy = Preferences.Load(path);
        Check(legacy.Current.Name == "Legacy" && legacy.Current.CooldownSeconds == 60,
            "legacy profiles without CooldownSeconds default to 60s");

        foreach (int invalid in new[] { 30, 960 })
        {
            File.WriteAllText(path, $$"""{"Profiles":[{"Name":"Bad","Threshold":75,"Grace":8,"CooldownSeconds":{{invalid}}}],"ActiveIndex":0}""");
            try { Preferences.Load(path); throw new Exception($"Invalid cooldown {invalid} accepted"); }
            catch (InvalidDataException) { Console.WriteLine($"PASS: invalid cooldown {invalid} rejected"); }
        }

        File.WriteAllText(path, """{"Profiles":[]}""");
        try { Preferences.Load(path); throw new Exception("Invalid profiles accepted"); }
        catch (InvalidDataException) { Console.WriteLine("PASS: invalid profiles rejected"); }
    }
    finally
    {
        File.Delete(path);
        Directory.Delete(folder);
    }
}

static void TestStartupHelpers()
{
    Check(StartupRegistration.BuildCommand(@"C:\Apps\Poise.exe") == "\"C:\\Apps\\Poise.exe\" --tray",
        "startup command quotes executable path with --tray");
    Check(StartupRegistration.HasTrayArg(["--tray"])
        && StartupRegistration.HasTrayArg(["--other", "--TRAY"])
        && !StartupRegistration.HasTrayArg(["--other"])
        && !StartupRegistration.HasTrayArg([])
        && !StartupRegistration.HasTrayArg(null),
        "startup --tray argument parsing");
}

static void TestUserNotificationState()
{
    Check(UserNotificationState.ShouldSuppress(QueryUserNotificationState.Busy)
        && UserNotificationState.ShouldSuppress(QueryUserNotificationState.RunningD3dFullScreen)
        && UserNotificationState.ShouldSuppress(QueryUserNotificationState.PresentationMode)
        && UserNotificationState.ShouldSuppress(QueryUserNotificationState.QuietTime),
        "DND, fullscreen, busy, and presentation states suppress live alerts");
    Check(!UserNotificationState.ShouldSuppress(QueryUserNotificationState.AcceptsNotifications)
        && !UserNotificationState.ShouldSuppress(QueryUserNotificationState.NotPresent)
        && !UserNotificationState.ShouldSuppress(QueryUserNotificationState.App),
        "normal notification states allow live alerts");
}

static void TestTrayIcons()
{
    using var icons = new TrayIcons();
    var normal = icons.Get(TrayIconState.Normal);
    var below = icons.Get(TrayIconState.BelowTarget);
    var muted = icons.Get(TrayIconState.Muted);
    Check(normal != null && below != null && muted != null
        && !ReferenceEquals(normal, below) && !ReferenceEquals(normal, muted) && !ReferenceEquals(below, muted)
        && ReferenceEquals(normal, icons.Get(TrayIconState.Normal)),
        "tray icons are cached per state with distinct handles");
    icons.Dispose();
    icons.Dispose();
    Console.WriteLine("PASS: tray icons dispose cleanly and idempotently");
}

static async Task TestCameraFeedLifecycle()
{
    int created = 0;
    var feed = new CameraFeed(
        System.Windows.Threading.Dispatcher.CurrentDispatcher,
        createEstimator: () => { created++; return new PoseEstimator(); },
        idleTimeout: TimeSpan.FromMilliseconds(50));
    Check(!feed.HasModel && feed.ModelLoadCount == 0 && created == 0,
        "camera feed defers PoseEstimator creation until camera opens");
    await feed.DisposeAsync();
    await feed.DisposeAsync();
    Check(!feed.HasModel && created == 0,
        "camera feed disposes cleanly without loading model");
    }

static void TestQuickWins()
{
    var today = new DateTime(2026, 12, 19);
    var sameDay = new DateTimeOffset(2026, 12, 19, 14, 30, 0, TimeZoneInfo.Local.GetUtcOffset(today));
    var priorDay = new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeZoneInfo.Local.GetUtcOffset(today));
    Check(MainWindow.FormatBaseline(null, today) == "No baseline"
        && MainWindow.FormatBaseline(sameDay, today) == $"Baseline {sameDay.LocalDateTime:h:mm tt}"
        && MainWindow.FormatBaseline(priorDay, today) == $"Baseline {priorDay.LocalDateTime:MMM d}",
        "baseline date formatting");

    var screen = new System.Windows.Rect(0, 0, 1920, 1080);
    Check(MainWindow.IsRectVisible(new(1500, 500, 364, 474), screen)
        && !MainWindow.IsRectVisible(new(2500, 100, 364, 474), screen)
        && !MainWindow.IsRectVisible(new(1890, 500, 364, 474), screen)
        && !MainWindow.IsRectVisible(new(double.NaN, 0, 364, 474), screen),
        "virtual screen visibility check");

    var area = new System.Windows.Rect(0, 0, 1920, 1032);
    var defaultPos = Reminder.ComputePosition(area, 336, 94, null);
    Check(defaultPos == new System.Windows.Point(1920 - 336 - 18, 1032 - 94 - 18), "reminder default bottom-right position");
    var mainAtTray = new System.Windows.Rect(1920 - 364 - 16, 1032 - 474 - 16, 364, 474);
    var abovePos = Reminder.ComputePosition(area, 336, 94, mainAtTray);
    var aboveRect = new System.Windows.Rect(abovePos, new System.Windows.Size(336, 94));
    Check(!aboveRect.IntersectsWith(mainAtTray) && abovePos.Y == mainAtTray.Top - 94 - 12, "reminder placed above overlapping window");
    var shortArea = new System.Windows.Rect(0, 0, 1280, 520);
    var tallMain = new System.Windows.Rect(1280 - 364 - 16, 30, 364, 474);
    var leftPos = Reminder.ComputePosition(shortArea, 336, 94, tallMain);
    var leftRect = new System.Windows.Rect(leftPos, new System.Windows.Size(336, 94));
    Check(!leftRect.IntersectsWith(tallMain) && leftPos.X == tallMain.Left - 336 - 12, "reminder placed left when no room above");

    var camA = new CameraDevice("cam-a", "Desk Cam");
    var camB = new CameraDevice("cam-b", "Laptop Cam");
    var (editOpts, editSel) = ProfileDialog.BuildCameraOptions([camB], camA, isEditing: true);
    Check(editOpts.Length == 2 && editSel is { Disconnected: true, Name: "Desk Cam (disconnected)" } && editSel.Device == camA,
        "disconnected saved camera preserved for desk edit");
    var (connOpts, connSel) = ProfileDialog.BuildCameraOptions([camA, camB], camA, isEditing: true);
    Check(connOpts.Length == 2 && connSel is { Disconnected: false } && connSel.Device == camA,
        "connected saved camera selected directly");
    var (newOpts, newSel) = ProfileDialog.BuildCameraOptions([camB], camA, isEditing: false);
    Check(newOpts.Length == 1 && newSel is { Disconnected: false } && newSel.Device == camB,
        "new desk omits disconnected placeholder");
}
