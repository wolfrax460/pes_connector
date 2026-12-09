namespace PesConnector.Input;

/// <summary>
/// Delivers the guest's normalized pad state to a separate local player on the host.
/// The room calls it from its input thread, so an implementation must return quickly and
/// must not block. No implementation that writes to a driver ships in this build: see
/// docs/ADR/0002-virtual-gamepad-gate.md.
/// </summary>
public interface IPadBackend : IDisposable
{
    /// <summary>Short name for diagnostics. It must not claim readiness that was not measured.</summary>
    string Name { get; }

    /// <summary>True only when the backend can deliver input on this machine right now.</summary>
    bool IsAvailable { get; }

    /// <summary>Delivers one state. Called with the neutral state when the guest leaves.</summary>
    void Submit(GamepadState state);
}

/// <summary>
/// Default backend. It accepts input and writes nothing, so the game never sees a guest pad.
/// Its availability is always false, and the UI reports the delivery path as not qualified.
/// </summary>
public sealed class NullPadBackend : IPadBackend
{
    public static NullPadBackend Instance { get; } = new();

    private NullPadBackend() { }

    public string Name => "No pad backend (not qualified)";

    public bool IsAvailable => false;

    public void Submit(GamepadState state) { }

    public void Dispose() { }
}
