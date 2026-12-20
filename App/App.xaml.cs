namespace Poise;

public partial class App : Application
{
    private readonly EventWaitHandle show = new(false, EventResetMode.AutoReset, @"Local\Poise.Show");
    private RegisteredWaitHandle? activation;
    private Mutex? instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        // This dashboard only repaints at camera rate. Avoid a persistent GPU
        // surface for an app intended to spend most of its life in the tray.
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);
        instance = new Mutex(true, @"Local\Poise.Posture", out bool first);
        if (!first)
        {
            show.Set();
            Shutdown();
            return;
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string path = Path.Join(localAppData, "Poise", "profiles.json");
        string legacyPath = Path.Join(localAppData, "Plumb", "profiles.json");
        if (!File.Exists(path) && File.Exists(legacyPath))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Copy(legacyPath, path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        try
        {
            Preferences prefs;
            try { prefs = Preferences.Load(path); }
            catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
            {
                string backup = path + $".{DateTime.Now:yyyyMMddHHmmss}.bak";
                File.Move(path, backup);
                MessageBox.Show($"Poise couldn’t read your settings. Your original file is safe at\n{backup}", "Poise");
                prefs = new();
            }
            bool startInTray = StartupRegistration.HasTrayArg(e.Args);
            var window = new MainWindow(prefs, path);
            MainWindow = window;
            activation = ThreadPool.RegisterWaitForSingleObject(show,
                (_, _) => Dispatcher.InvokeAsync(window.Restore), null, Timeout.Infinite, false);
            if (!startInTray) window.Show();
            window.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Poise could not start", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        (MainWindow as MainWindow)?.Finish();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        activation?.Unregister(null);
        instance?.Dispose();
        show.Dispose();
        base.OnExit(e);
    }
}
