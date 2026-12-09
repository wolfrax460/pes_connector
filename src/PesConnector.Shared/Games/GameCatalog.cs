using System.Diagnostics;

namespace PesConnector.Games;

/// <summary>Read-only local result of inspecting a selected executable. Nothing is launched or uploaded.</summary>
public sealed record GameProbe(
    string? Path,
    string FileName,
    bool Exists,
    long SizeBytes,
    string? ProductName,
    string? FileVersion,
    string Compatibility,
    string Detail)
{
    public static GameProbe None { get; } = new(null, "No game selected", false, 0, null, null,
        "UNKNOWN", "Select the authorized PES 2017 executable on the host PC. The guest needs no game copy.");
}

public static class GameCatalog
{
    /// <summary>Known executable names. Anything else needs an explicit authorized custom path.</summary>
    public static readonly string[] KnownExecutables = ["PES2017.exe", "FC 2026.exe", "PES2017_FC26.exe"];

    public static bool IsKnownExecutable(string? fileName) =>
        KnownExecutables.Any(name => string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads local metadata only. The patch release, data pack and provenance stay UNKNOWN.</summary>
    public static GameProbe Inspect(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return GameProbe.None;

        string full;
        try
        {
            full = System.IO.Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new GameProbe(path, System.IO.Path.GetFileName(path), false, 0, null, null, "UNKNOWN",
                "The path is not a valid local file path.");
        }

        var fileName = System.IO.Path.GetFileName(full);
        if (!File.Exists(full))
        {
            return new GameProbe(full, fileName, false, 0, null, null, "UNKNOWN",
                "The file is missing. Reselect the authorized installation.");
        }

        long size = 0;
        string? product = null;
        string? version = null;
        try
        {
            size = new FileInfo(full).Length;
            var info = FileVersionInfo.GetVersionInfo(full);
            product = string.IsNullOrWhiteSpace(info.ProductName) ? null : info.ProductName;
            version = string.IsNullOrWhiteSpace(info.FileVersion) ? null : info.FileVersion;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Metadata is optional. The path itself stays reported.
        }

        var known = IsKnownExecutable(fileName);
        return new GameProbe(full, fileName, true, size, product, version,
            known ? "UNKNOWN" : "UNKNOWN",
            known
                ? "Known executable name. Patch release, data pack and provenance are not verified by this app."
                : "Custom executable name. Verify that it is an authorized copy before you start a session.");
    }
}
