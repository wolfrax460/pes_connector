using System.Text;
using PesConnector.Games;
using PesConnector.Networking;
using PesConnector.Ui;

namespace PesConnector.Platform;

internal static class AppPaths
{
    public static string DataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PesConnector");

    public static string SettingsFile => Path.Combine(DataFolder, "settings.json");

    public static string DiagnosticsFolder => Path.Combine(DataFolder, "diagnostics");
}

/// <summary>
/// Writes a local support report with masked addresses. It never contains the room PIN,
/// key captures, payloads, file paths, host names or device identifiers.
/// </summary>
internal static class Diagnostics
{
    public static string Write(AppServices services)
    {
        Directory.CreateDirectory(AppPaths.DiagnosticsFolder);
        var path = Path.Combine(AppPaths.DiagnosticsFolder,
            $"report-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllText(path, Build(services), new UTF8Encoding(false));
        return path;
    }

    public static string Build(AppServices services)
    {
        var builder = new StringBuilder();
        builder.AppendLine("PES Connector local diagnostics");
        builder.AppendLine($"Generated: {DateTimeOffset.Now:O}");
        builder.AppendLine($"App version: {services.Version}");
        builder.AppendLine($"OS: {PlatformProbe.WindowsVersion()}");
        builder.AppendLine($"Runtime: {Environment.Version}");
        builder.AppendLine("Reported status: " + services.Status);
        builder.AppendLine();

        builder.AppendLine("[Adapters]");
        var adapters = LanAddressing.Adapters();
        if (adapters.Count == 0) builder.AppendLine("none");
        foreach (var adapter in adapters)
            builder.AppendLine($"{Mask(adapter.Address.ToString())}/{adapter.PrefixLength} type={adapter.Name}");
        builder.AppendLine();

        builder.AppendLine("[Probe]");
        builder.AppendLine(services.Probe is null ? "not running" : "listening");
        builder.AppendLine(services.ProbeRoundTripMs is null
            ? "round trip: not measured"
            : $"round trip to {Mask(services.ProbeTarget)}: {services.ProbeRoundTripMs:F1} ms (TCP diagnostic)");
        builder.AppendLine();

        builder.AppendLine("[Room]");
        var host = services.Host;
        builder.AppendLine(host is null
            ? "host: closed"
            : $"host: {host.State}, guest present: {host.GuestName is not null}");
        builder.AppendLine(host is null ? "PIN: n/a" : "PIN: withheld");
        builder.AppendLine($"input frames received: {host?.FramesReceived ?? 0}, dropped: {host?.FramesDropped ?? 0}");
        var guest = services.Guest;
        builder.AppendLine(guest is null
            ? "guest: not paired"
            : $"guest: paired, slot {guest.InputSlot}, rtt {(guest.RoundTripMs is null ? "not measured" : $"{guest.RoundTripMs:F1} ms")}");
        builder.AppendLine();

        builder.AppendLine("[Game]");
        var game = GameCatalog.Inspect(services.Settings.GamePath);
        builder.AppendLine($"selected: {game.FileName}");
        builder.AppendLine($"exists: {game.Exists}, product: {game.ProductName ?? "unknown"}, version: {game.FileVersion ?? "unknown"}");
        builder.AppendLine($"compatibility: {game.Compatibility}");
        builder.AppendLine();

        builder.AppendLine("[Prerequisites]");
        foreach (var item in Prerequisites.Check(services.Settings.GamePath, services.Host is not null))
            builder.AppendLine($"{item.Name}: {item.State}");
        builder.AppendLine();

        builder.AppendLine("[Known limits]");
        builder.AppendLine("No gameplay latency, frame pacing, encode or decode time was measured.");
        builder.AppendLine("WAN traffic was not measured; adapter byte counters cover the whole local adapter.");
        builder.AppendLine("No approved signed virtual pad backend is wired to the guest input channel.");
        return builder.ToString();
    }

    private static string Mask(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return "unknown";
        var parts = address.Split('.');
        return parts.Length == 4 ? $"{parts[0]}.{parts[1]}.x.x" : "unknown";
    }
}
