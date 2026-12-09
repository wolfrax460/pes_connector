namespace PesConnector.Input;

[Flags]
public enum PadButton : ushort
{
    None = 0,
    DpadUp = 1 << 0,
    DpadDown = 1 << 1,
    DpadLeft = 1 << 2,
    DpadRight = 1 << 3,
    Start = 1 << 4,
    Back = 1 << 5,
    LeftThumb = 1 << 6,
    RightThumb = 1 << 7,
    LeftShoulder = 1 << 8,
    RightShoulder = 1 << 9,
    A = 1 << 10,
    B = 1 << 11,
    X = 1 << 12,
    Y = 1 << 13,
}

/// <summary>
/// Normalized controller state. Axis range is the signed 16-bit range used by the
/// Xbox controller profile. It is transport neutral and safe to parse from a peer.
/// </summary>
public readonly record struct GamepadState(
    ushort Buttons,
    byte LeftTrigger,
    byte RightTrigger,
    short LeftX,
    short LeftY,
    short RightX,
    short RightY)
{
    public const int WireSize = 12;

    public static readonly GamepadState Neutral = new(0, 0, 0, 0, 0, 0, 0);

    public bool Has(PadButton button) => ((PadButton)Buttons).HasFlag(button);

    public GamepadState With(PadButton button, bool pressed)
    {
        var value = (PadButton)Buttons;
        value = pressed ? value | button : value & ~button;
        return this with { Buttons = (ushort)value };
    }

    /// <summary>Clamps hostile values so a peer cannot inject out-of-range state.</summary>
    public GamepadState Sanitized() => this with
    {
        Buttons = (ushort)(Buttons & 0x3FFF),
        LeftTrigger = LeftTrigger,
        RightTrigger = RightTrigger,
        LeftX = Clamp(LeftX),
        LeftY = Clamp(LeftY),
        RightX = Clamp(RightX),
        RightY = Clamp(RightY),
    };

    private static short Clamp(short value) => value == short.MinValue ? (short)-32767 : value;

    public void WriteTo(Span<byte> destination)
    {
        if (destination.Length < WireSize) throw new ArgumentException("Input buffer is too small.", nameof(destination));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(destination, Buttons);
        destination[2] = LeftTrigger;
        destination[3] = RightTrigger;
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(destination[4..], LeftX);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(destination[6..], LeftY);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(destination[8..], RightX);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(destination[10..], RightY);
    }

    public byte[] ToBytes()
    {
        var bytes = new byte[WireSize];
        WriteTo(bytes);
        return bytes;
    }

    public static bool TryRead(ReadOnlySpan<byte> source, out GamepadState state)
    {
        state = Neutral;
        if (source.Length != WireSize) return false;
        state = new GamepadState(
            System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(source),
            source[2],
            source[3],
            System.Buffers.Binary.BinaryPrimitives.ReadInt16BigEndian(source[4..]),
            System.Buffers.Binary.BinaryPrimitives.ReadInt16BigEndian(source[6..]),
            System.Buffers.Binary.BinaryPrimitives.ReadInt16BigEndian(source[8..]),
            System.Buffers.Binary.BinaryPrimitives.ReadInt16BigEndian(source[10..])).Sanitized();
        return true;
    }

    /// <summary>Short text for the controller test panel. No values are invented.</summary>
    public string Describe()
    {
        var buttons = (PadButton)Buttons;
        var pressed = Enum.GetValues<PadButton>()
            .Where(button => button != PadButton.None && buttons.HasFlag(button))
            .Select(button => button.ToString());
        var text = string.Join(' ', pressed);
        return $"LX {LeftX,6} LY {LeftY,6} RX {RightX,6} RY {RightY,6} LT {LeftTrigger,3} RT {RightTrigger,3}"
            + (text.Length > 0 ? $"  [{text}]" : "  [no buttons]");
    }
}

/// <summary>Keyboard to gamepad map used for the guest's separate control slot.</summary>
public sealed class GuestControlMap
{
    public static readonly string[] Actions =
        ["Up", "Down", "Left", "Right", "Pass", "Shoot", "Through", "Sprint", "Switch", "Start"];

    private static readonly Dictionary<string, PadButton> Buttons = new(StringComparer.Ordinal)
    {
        ["Pass"] = PadButton.A,
        ["Shoot"] = PadButton.B,
        ["Through"] = PadButton.X,
        ["Sprint"] = PadButton.Y,
        ["Switch"] = PadButton.LeftShoulder,
        ["Start"] = PadButton.Start,
    };

    public Dictionary<string, string> Bindings { get; set; } = DefaultBindings();

    public int DeadzonePercent { get; set; } = 12;

    public static Dictionary<string, string> DefaultBindings() => new(StringComparer.Ordinal)
    {
        ["Up"] = "Up",
        ["Down"] = "Down",
        ["Left"] = "Left",
        ["Right"] = "Right",
        ["Pass"] = "Z",
        ["Shoot"] = "X",
        ["Through"] = "C",
        ["Sprint"] = "Space",
        ["Switch"] = "Q",
        ["Start"] = "Enter",
    };

    public GuestControlMap Clone() => new()
    {
        Bindings = new Dictionary<string, string>(Bindings, StringComparer.Ordinal),
        DeadzonePercent = DeadzonePercent,
    };

    /// <summary>Removes unknown actions and duplicate keys so a loaded file cannot create two owners for one key.</summary>
    public void Normalize()
    {
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in Actions)
        {
            if (!Bindings.TryGetValue(action, out var key)) continue;
            var clean = (key ?? string.Empty).Trim();
            if (!IsValidKeyName(clean) || !used.Add(clean)) continue;
            bindings[action] = clean;
        }

        foreach (var action in Actions)
        {
            if (bindings.ContainsKey(action)) continue;
            var fallback = DefaultBindings()[action];
            if (used.Add(fallback)) bindings[action] = fallback;
        }

        Bindings = bindings;
        DeadzonePercent = Math.Clamp(DeadzonePercent, 0, 40);
    }

    public static bool IsValidKeyName(string name) =>
        name.Length is > 0 and <= 16 && !name.Any(char.IsControl);

    /// <summary>Maps pressed key names to a gamepad state. Unbound keys do not contribute.</summary>
    public GamepadState Evaluate(IReadOnlySet<string> pressed, (short X, short Y)? analog = null)
    {
        var state = GamepadState.Neutral;
        foreach (var (action, key) in Bindings)
        {
            if (!pressed.Contains(key)) continue;
            if (Buttons.TryGetValue(action, out var button))
                state = state.With(button, true);
        }

        const short full = 32767;
        short x = 0, y = 0;
        if (pressed.Contains(KeyFor("Left"))) x = -full;
        if (pressed.Contains(KeyFor("Right"))) x = full;
        if (pressed.Contains(KeyFor("Up"))) y = -full;
        if (pressed.Contains(KeyFor("Down"))) y = full;
        if (analog is { } stick && (stick.X != 0 || stick.Y != 0))
        {
            x = stick.X;
            y = stick.Y;
        }

        state = state with
        {
            LeftX = ApplyDeadzone(x),
            LeftY = ApplyDeadzone(y),
        };
        return state.Sanitized();
    }

    private string KeyFor(string action) => Bindings.TryGetValue(action, out var key) ? key : string.Empty;

    private short ApplyDeadzone(short value)
    {
        var deadzone = (int)(32767.0 * (DeadzonePercent / 100.0));
        if (Math.Abs((int)value) <= deadzone) return 0;
        return value;
    }
}
