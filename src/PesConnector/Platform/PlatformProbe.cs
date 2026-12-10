using Microsoft.Win32;

namespace PesConnector.Platform;

/// <summary>Read-only checks of locally installed components. Nothing is installed, started or changed.</summary>
internal static class PlatformProbe
{
    public static bool ServiceRegistered(string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
            return key is not null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public static bool ProgramFilesDirectory(string name)
    {
        try
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return Directory.Exists(Path.Combine(root, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static bool LocalAppDataDirectory(params string[] parts)
    {
        try
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Directory.Exists(Path.Combine([root, .. parts]));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static string Describe(string detected, string missing) => detected;

    public static string WindowsVersion()
    {
        try
        {
            return $"{Environment.OSVersion.VersionString} (build {Environment.OSVersion.Version.Build})";
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return "Unknown Windows version";
        }
    }
}

internal sealed record Prerequisite(string Name, string State, string Detail, bool Ok);

internal static class Prerequisites
{
    /// <summary>Checks only what this computer can observe. A missing item is reported as not found, never assumed.</summary>
    public static IReadOnlyList<Prerequisite> Check(string? gamePath, bool isHost)
    {
        var list = new List<Prerequisite>();

        var game = Games.GameCatalog.Inspect(gamePath);
        list.Add(new Prerequisite("Authorized game executable",
            !game.Exists ? "Not selected" : "Selected, provenance unverified",
            game.Detail, game.Exists));

        var sunshine = PlatformProbe.ProgramFilesDirectory("Sunshine") || PlatformProbe.ServiceRegistered("sunshine");
        list.Add(new Prerequisite("Sunshine host (video encode)", sunshine ? "Detected" : "Not found",
            "Installed separately from the official release. This app does not install it.", sunshine));

        var moonlight = PlatformProbe.ProgramFilesDirectory("Moonlight") ||
                        PlatformProbe.LocalAppDataDirectory("Moonlight");
        list.Add(new Prerequisite("Moonlight client (video decode)", moonlight ? "Detected" : "Not found",
            "Needed on the guest PC only.", moonlight));

        var backend = PlatformProbe.ServiceRegistered("ViGEmBus");
        list.Add(new Prerequisite("Signed virtual gamepad backend",
            backend ? "ViGEmBus service detected" : "Not qualified",
            backend
                ? "Detected, but no approved backend is wired to the guest input channel."
                : "No approved signed backend is installed. Guest input cannot reach the game yet.",
            false));

        list.Add(new Prerequisite("Windows Firewall rule",
            "Not checked",
            "A scoped inbound rule for ports 42717-42719 is required on the host. Approval is needed before a change.",
            false));

        list.Add(new Prerequisite(isHost ? "Local LAN adapter" : "Local LAN adapter",
            Networking.LanAddressing.Adapters().Count > 0 ? "Detected" : "Not found",
            "Ethernet, Wi-Fi or hotspot address on a private range, routed directly.", 
            Networking.LanAddressing.Adapters().Count > 0));

        return list;
    }
}

internal static class LocalComponents
{
    public static bool Sunshine() =>
        PlatformProbe.ProgramFilesDirectory("Sunshine") || PlatformProbe.ServiceRegistered("SunshineService");

    public static bool Moonlight() =>
        PlatformProbe.ProgramFilesDirectory("Moonlight Game Streaming") ||
        PlatformProbe.ProgramFilesDirectory("Moonlight") ||
        PlatformProbe.LocalAppDataDirectory("Moonlight");

    public static bool PadService() => PlatformProbe.ServiceRegistered("ViGEmBus");
}
