using System.Runtime.InteropServices;
using PesConnector.Input;

namespace PesConnector.Platform;

/// <summary>Reads physical Xbox-compatible pads. Read only: it cannot create a virtual pad.</summary>
internal static class XInputReader
{
    private const uint ErrorSuccess = 0;
    public const int MaxSlots = 4;

    public static bool TryRead(int slot, out GamepadState state)
    {
        state = GamepadState.Neutral;
        if (slot is < 0 or >= MaxSlots) return false;
        if (!TryGetState((uint)slot, out var raw)) return false;

        state = new GamepadState(raw.Gamepad.Buttons, raw.Gamepad.LeftTrigger, raw.Gamepad.RightTrigger,
            raw.Gamepad.LeftX, raw.Gamepad.LeftY, raw.Gamepad.RightX, raw.Gamepad.RightY);
        return true;
    }

    /// <summary>Slots that currently report a connected pad. The index is the Windows slot, not a game side.</summary>
    public static IReadOnlyList<int> ConnectedSlots()
    {
        var slots = new List<int>();
        for (var slot = 0; slot < MaxSlots; slot++)
        {
            if (TryRead(slot, out _)) slots.Add(slot);
        }

        return slots;
    }

    private static bool TryGetState(uint index, out XInputState state)
    {
        state = default;
        try
        {
            return XInputGetState(index, out state) == ErrorSuccess;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint index, out XInputState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short LeftX;
        public short LeftY;
        public short RightX;
        public short RightY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }
}
