namespace Poise;

internal sealed record CameraOption(CameraDevice Device, string Name, bool Disconnected = false);

public partial class ProfileDialog : Window
{
    private readonly Preferences preferences;
    private readonly Profile? editing;

    internal ProfileDialog(Preferences preferences, bool create)
    {
        InitializeComponent();
        this.preferences = preferences;
        editing = create ? null : preferences.Current;
        Title = create ? "New desk" : "Edit desk";
        DialogHeading.Text = Title;
        TitleBox.Text = editing?.Name ?? "";
        Delete.Visibility = !create && preferences.Profiles.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Save.IsEnabled = false;
        Note.Text = "Finding cameras…";
        Loaded += async (_, _) =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
            try
            {
                var devices = await CameraDevice.ListAsync();
                var (options, selected) = BuildCameraOptions(devices, editing != null ? editing.Camera : preferences.Current.Camera, editing != null);
                Cameras.ItemsSource = options;
                Cameras.SelectedItem = selected;
                if (options.Length == 0) Note.Text = "Connect a camera, then reopen this dialog.";
            }
            catch (Exception) { Note.Text = "Cannot list cameras. Check Windows camera privacy settings."; }
        };
    }

    internal static (CameraOption[] Options, CameraOption? Selected) BuildCameraOptions(
        CameraDevice[] devices, CameraDevice? savedCamera, bool isEditing)
    {
        var options = devices.Select(d => new CameraOption(d, d.Name)).ToList();
        var match = savedCamera == null ? null : options.FirstOrDefault(o => o.Device.Id == savedCamera.Id);
        if (match != null) return (options.ToArray(), match);

        if (isEditing && savedCamera != null)
        {
            var placeholder = new CameraOption(savedCamera, $"{savedCamera.Name} (disconnected)", Disconnected: true);
            options.Insert(0, placeholder);
            return (options.ToArray(), placeholder);
        }

        return (options.ToArray(), options.FirstOrDefault());
    }

    private void OnDrag(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) DragMove();
    }

    private void CameraChanged(object sender, SelectionChangedEventArgs e)
    {
        var option = Cameras.SelectedItem as CameraOption;
        Save.IsEnabled = option != null;
        bool reset = editing?.Baseline != null && option?.Device.Id != editing.Camera?.Id;
        Note.Text = option?.Disconnected == true
            ? "Your saved camera is disconnected. You can still rename this desk without losing its baseline, or choose a replacement."
            : reset
                ? "Changing cameras clears this profile’s baseline. Capture a new one after saving."
                : "Use a separate profile for each desk or camera angle. Each has its own baseline and alert settings.";
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        string name = TitleBox.Text.Trim();
        if (name.Length == 0 || preferences.Profiles.Any(p => p != editing && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            Note.Text = name.Length == 0 ? "Enter a profile name." : "That name is already in use.";
            TitleBox.Focus();
            return;
        }
        if (Cameras.SelectedItem is not CameraOption option) return;
        var device = option.Device;
        var profile = editing ?? new Profile();
        if (device.Id != profile.Camera?.Id)
        {
            profile.Baseline = null;
            profile.Calibrated = null;
        }
        profile.Name = name;
        profile.Camera = device;
        if (editing == null)
        {
            preferences.Profiles.Add(profile);
            preferences.ActiveIndex = preferences.Profiles.Count - 1;
        }
        DialogResult = true;
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (editing == null || preferences.Profiles.Count < 2) return;
        if (MessageBox.Show(this, $"Delete “{editing.Name}” and its baseline?", "Delete profile",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        preferences.Profiles.Remove(editing);
        preferences.ActiveIndex = 0;
        DialogResult = true;
    }
}
