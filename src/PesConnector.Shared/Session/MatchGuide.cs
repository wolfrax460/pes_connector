namespace PesConnector.Session;

public enum GuideState
{
    /// <summary>Observed by this app as complete.</summary>
    Done,

    /// <summary>Not complete yet, and the app can see that.</summary>
    ToDo,

    /// <summary>The person does this in another program. This app cannot observe it.</summary>
    Manual,

    /// <summary>Cannot be completed in this build. The reason is in the detail text.</summary>
    Blocked,
}

public sealed record GuideStep(GuideState State, string Title, string Detail)
{
    public string StateLabel => State switch
    {
        GuideState.Done => "Done",
        GuideState.ToDo => "To do",
        GuideState.Manual => "Do in another app",
        _ => "Not available yet",
    };
}

/// <summary>What the app could observe on this PC. Unknown values are false, never assumed.</summary>
public sealed record MatchFacts(
    bool RoomOpen,
    bool GuestPaired,
    bool SunshineFound,
    bool MoonlightFound,
    bool PadServiceFound,
    string? HostAddress);

/// <summary>
/// Turns observed facts into the plain next steps for a match. It never reports a step as done unless
/// the app saw it. Streaming and the game are separate programs, so those steps are "Manual" at best.
/// </summary>
public static class MatchGuide
{
    public const string SunshineWebAddress = "https://localhost:47990";

    public static IReadOnlyList<GuideStep> ForHost(MatchFacts facts) =>
    [
        facts.RoomOpen
            ? new GuideStep(GuideState.Done, "Open the room", "The room is open on this PC.")
            : new GuideStep(GuideState.ToDo, "Open the room", "Choose the adapter that matches your hotspot or Wi-Fi, then press Open room."),
        facts.GuestPaired
            ? new GuideStep(GuideState.Done, "Friend pairs", "Your friend is paired to this room.")
            : new GuideStep(GuideState.ToDo, "Friend pairs",
                $"Tell your friend the address {facts.HostAddress ?? "shown above"} and the 6-digit PIN."),
        facts.SunshineFound
            ? new GuideStep(GuideState.Manual, "Set up Sunshine",
                $"Sunshine was found. Open {SunshineWebAddress} on this PC, set a username and password, and add PES as an application.")
            : new GuideStep(GuideState.ToDo, "Install Sunshine",
                "Sunshine was not found. Install the official release from the Sunshine project, then open "
                + $"{SunshineWebAddress} to set a username and password."),
        facts.PadServiceFound
            ? new GuideStep(GuideState.Blocked, "Player 2 gamepad",
                "A virtual gamepad service exists on this PC, but this app does not drive it yet. Your friend's controls will not reach the game from here.")
            : new GuideStep(GuideState.Blocked, "Player 2 gamepad",
                "No approved virtual gamepad is set up, and this app does not install one. Until that is approved, only the host can control a player."),
        new GuideStep(GuideState.Manual, "Start the game from Sunshine",
            "Your friend picks the PES application in Moonlight. Run only a copy of the game you are allowed to use."),
    ];

    public static IReadOnlyList<GuideStep> ForGuest(MatchFacts facts) =>
    [
        facts.GuestPaired
            ? new GuideStep(GuideState.Done, "Pair with the host", "You are paired with the host's room.")
            : new GuideStep(GuideState.ToDo, "Pair with the host", "Use Nearby rooms, or type the host's IP and the 6-digit room PIN."),
        facts.MoonlightFound
            ? new GuideStep(GuideState.Done, "Moonlight installed", "Moonlight was found on this PC.")
            : new GuideStep(GuideState.ToDo, "Install Moonlight", "Moonlight was not found. Install the official release from the Moonlight project."),
        new GuideStep(GuideState.Manual, "Add the host in Moonlight",
            $"In Moonlight choose Add PC and type {facts.HostAddress ?? "the host's IP"}. "
            + "Moonlight then shows a pairing PIN. Enter that PIN in Sunshine on the host. It is a different PIN from the room PIN."),
        new GuideStep(GuideState.Manual, "Start the game stream",
            "In Moonlight open the PES application. Start with a low resolution such as 480p at 30 FPS."),
    ];
}
