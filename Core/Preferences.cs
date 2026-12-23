using System.Text.Json;
using System.Text.Json.Serialization;

namespace Poise;

public sealed class Profile
{
    public string Name { get; set; } = "My desk";
    public CameraDevice? Camera { get; set; }
    public Posture? Baseline { get; set; }
    public DateTimeOffset? Calibrated { get; set; }
    public int Threshold { get; set; } = 75;
    public int Grace { get; set; } = 8;
    public int CooldownSeconds { get; set; } = 60;
    public bool Notification { get; set; } = true;
    public bool Sound { get; set; }

    [JsonIgnore]
    public string Summary
    {
        get
        {
            string cam = string.IsNullOrWhiteSpace(Camera?.Name) ? "Default camera" : Camera.Name;
            string cal = Calibrated is { } date
                ? $"Saved {date.LocalDateTime:MMM d, h:mm tt}"
                : "No baseline";
            return $"{cam} · {cal}";
        }
    }
}

public sealed class Preferences
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public List<Profile> Profiles { get; set; } = [new()];
    public int ActiveIndex { get; set; }
    public bool Paused { get; set; }
    [JsonIgnore] public Profile Current => Profiles[ActiveIndex];

    public static Preferences Load(string path)
    {
        if (!File.Exists(path)) return new();
        var data = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path));
        if (data?.Profiles is not { Count: > 0 } || (uint)data.ActiveIndex >= data.Profiles.Count
            || data.Profiles.Any(p => p == null || string.IsNullOrWhiteSpace(p.Name)
                || p.Threshold is < 50 or > 95 || p.Grace is < 2 or > 60
                || p.CooldownSeconds is < 60 or > 900
                || p.Camera is { Id: null or "" } || p.Baseline is { Span: < 0.026 }
                || p.Baseline != null && p.Camera == null))
            throw new InvalidDataException("Invalid profile settings.");
        return data;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(temporary, path, true);
    }
}
