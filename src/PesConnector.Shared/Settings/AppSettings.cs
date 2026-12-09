using System.Text.Json;
using System.Text.Json.Serialization;
using PesConnector.Input;

namespace PesConnector.Settings;

public enum VideoProfile
{
    Economy,
    Balanced,
    High,
    Ultra,
}

public readonly record struct VideoProfileInfo(VideoProfile Profile, string Label, int Width, int Height, int Fps,
    int TargetKbps, string Notes);

public static class VideoProfileCatalog
{
    public static readonly VideoProfileInfo[] All =
    [
        new(VideoProfile.Economy, "Economy", 854, 480, 30, 1500, "First proof profile. Intel Quick Sync H.264 synthetic encode passed."),
        new(VideoProfile.Balanced, "Balanced", 1280, 720, 30, 3000, "Compare only after the 480p30 baseline is stable."),
        new(VideoProfile.High, "High", 1280, 720, 60, 5000, "Needs headroom on both PCs. Not measured."),
        new(VideoProfile.Ultra, "High 1080", 1920, 1080, 60, 10000, "Qualified hosts only. Not measured."),
    ];

    public static VideoProfileInfo Get(VideoProfile profile) => All.First(info => info.Profile == profile);

    /// <summary>Rough local payload per hour of video at the target bitrate, excluding protocol overhead.</summary>
    public static double GigabytesPerHour(VideoProfile profile) => Get(profile).TargetKbps * 3600.0 / 8 / 1024 / 1024;
}

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string? GamePath { get; set; }
    public string? AdapterAddress { get; set; }
    public string RoomName { get; set; } = "Local Room";
    public string HostName { get; set; } = "Host PC";
    public string GuestName { get; set; } = "Guest";
    public string? LastJoinAddress { get; set; }
    public VideoProfile Profile { get; set; } = VideoProfile.Economy;
    public int FpsTarget { get; set; } = 30;
    public bool AudioEnabled { get; set; } = true;
    public bool ReducedMotion { get; set; }
    public bool HighContrast { get; set; }
    public bool NeutralizeOnFocusLoss { get; set; } = true;
    public GuestControlMap Controls { get; set; } = new();

    [JsonIgnore]
    public string? LoadWarning { get; private set; }

    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            if (loaded is null)
            {
                return new AppSettings { LoadWarning = "Settings file was empty. Defaults are in use." };
            }

            loaded.Sanitize();
            return loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                       or NotSupportedException)
        {
            return new AppSettings { LoadWarning = "Settings could not be read. Defaults are in use." };
        }
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public void Sanitize()
    {
        RoomName = Trim(RoomName, "Local Room");
        HostName = Trim(HostName, "Host PC");
        GuestName = Trim(GuestName, "Guest");
        GamePath = string.IsNullOrWhiteSpace(GamePath) ? null : GamePath;
        AdapterAddress = string.IsNullOrWhiteSpace(AdapterAddress) ? null : AdapterAddress;
        LastJoinAddress = string.IsNullOrWhiteSpace(LastJoinAddress) ? null : LastJoinAddress;
        FpsTarget = FpsTarget switch
        {
            30 or 60 => FpsTarget,
            _ => 30,
        };
        Controls ??= new GuestControlMap();
        Controls.Normalize();
    }

    private static string Trim(string? value, string fallback)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0) return fallback;
        return text.Length > 32 ? text[..32] : text;
    }

    /// <summary>Writes through a temporary file so a crash cannot leave a half written settings file.</summary>
    public void Save(string path)
    {
        Sanitize();
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, SerializerOptions));
        File.Move(temporary, path, overwrite: true);
        LoadWarning = null;
    }
}
