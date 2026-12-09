using System.Net;
using System.Net.NetworkInformation;
using PesConnector.Games;
using PesConnector.Input;
using PesConnector.Networking;
using PesConnector.Platform;
using PesConnector.Session;
using PesConnector.Settings;

namespace PesConnector.Ui;

/// <summary>
/// Owns the settings, the diagnostic probe, the discovery browser and the input room.
/// Pages call these methods and refresh from <see cref="Changed"/>; no page invents state.
/// </summary>
internal sealed class AppServices : IDisposable
{
    private readonly System.Windows.Forms.Timer padTimer = new() { Interval = 16 };
    private readonly SynchronizationContext? uiContext;
    private string status = "Ready.";
    private int disposed;

    public AppSettings Settings { get; private set; }
    public string SettingsPath { get; }
    public RoomDiscoveryBrowser Browser { get; }
    public LanProbe? Probe { get; private set; }
    public RoomHost? Host { get; private set; }
    public RoomGuest? Guest { get; private set; }
    public RoomDiscoveryHost? Advertiser { get; private set; }
    public GlobalKeyCapture? Keys { get; private set; }
    public GamepadState GuestInput { get; private set; } = GamepadState.Neutral;
    public GamepadState LocalPad { get; private set; } = GamepadState.Neutral;
    public int LocalPadSlot { get; private set; } = -1;
    public int GuestFramesReceived { get; private set; }
    public DateTimeOffset? GuestInputAt { get; private set; }
    public double? ProbeRoundTripMs { get; private set; }
    public string? ProbeTarget { get; private set; }
    public DateTimeOffset? ProbeMeasuredAt { get; private set; }
    public long AdapterBytesAtStart { get; private set; }
    public string Status => status;
    public string Version => typeof(AppServices).Assembly.GetName().Version?.ToString(3) ?? "0.2.0";

    public event EventHandler? Changed;

    public AppServices(string settingsPath)
    {
        SettingsPath = settingsPath;
        Settings = AppSettings.Load(settingsPath);
        Settings.Sanitize();
        uiContext = SynchronizationContext.Current;
        Browser = new RoomDiscoveryBrowser();
        padTimer.Tick += (_, _) => PollLocalPad();
        padTimer.Start();
    }

    public string SettingsFolder => Path.GetDirectoryName(SettingsPath) ?? ".";

    public LanAdapter[] Adapters() => LanAddressing.Adapters().ToArray();

    public LanAdapter? SelectedAdapter()
    {
        var adapters = Adapters();
        if (Settings.AdapterAddress is not null
            && IPAddress.TryParse(Settings.AdapterAddress, out var address)
            && adapters.FirstOrDefault(adapter => adapter.Address.Equals(address)) is { } match)
            return match;
        return adapters.FirstOrDefault();
    }

    public void SelectAdapter(LanAdapter adapter)
    {
        Settings.AdapterAddress = adapter.Address.ToString();
        SaveSettings();
        Notify($"Adapter set to {adapter.Address}.");
    }

    public void SaveSettings()
    {
        try
        {
            Settings.Save(SettingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status = $"Settings could not be saved: {ex.Message}";
        }

        Notify(status, silent: true);
    }

    public GameProbe Game => GameCatalog.Inspect(Settings.GamePath);

    public void SetGamePath(string path)
    {
        Settings.GamePath = path;
        SaveSettings();
        Notify("Game path saved.");
    }

    /// <summary>Posts a change to the UI thread so handlers can update controls safely.</summary>
    public void Notify(string? message = null, bool silent = false)
    {
        if (!silent && message is not null) status = message;
        if (disposed != 0) return;
        if (uiContext is not null && SynchronizationContext.Current != uiContext)
        {
            uiContext.Post(_ => Changed?.Invoke(this, EventArgs.Empty), null);
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void StartProbe(LanAdapter adapter)
    {
        StopProbe();
        Probe = new LanProbe(adapter.Address);
        Notify($"Diagnostic probe listening on {adapter.Address}:{LanProbe.Port}. This is not a game room.");
    }

    public void StopProbe()
    {
        Probe?.Dispose();
        Probe = null;
    }

    public async Task<double> TestProbeAsync(IPAddress target, CancellationToken token)
    {
        var milliseconds = await LanProbe.CheckAsync(target, token).ConfigureAwait(true);
        ProbeRoundTripMs = milliseconds;
        ProbeTarget = target.ToString();
        ProbeMeasuredAt = DateTimeOffset.Now;
        Notify($"Diagnostic TCP round trip to {target}: {milliseconds:F1} ms. Not gameplay latency.");
        return milliseconds;
    }

    public async Task StartHostAsync(string roomName, CancellationToken token)
    {
        if (Host is not null) throw new InvalidOperationException("A room is already open.");
        var adapter = SelectedAdapter() ?? throw new InvalidOperationException("No local adapter is available.");

        var host = new RoomHost(new RoomHostOptions(roomName, Settings.HostName, adapter));
        host.Changed += (_, _) => Notify();
        host.InputReceived += state =>
        {
            GuestInput = state;
            GuestInputAt = DateTimeOffset.UtcNow;
            Interlocked.Increment(ref guestFrames);
            Notify();
        };
        Host = host;
        AdapterBytesAtStart = AdapterBytes(adapter.Address);
        try
        {
            Advertiser = new RoomDiscoveryHost(adapter, host.Announcement);
        }
        catch (System.Net.Sockets.SocketException)
        {
            // Discovery is optional. The room is still usable with a manual address.
            status = "Room open. Discovery broadcast failed on this adapter; share the address and PIN manually.";
        }

        Settings.RoomName = roomName;
        SaveSettings();
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        Notify($"Room '{roomName}' is open on {adapter.Address}:{host.Port}. PIN {host.Pin}.");
    }

    private int guestFrames;

    public async Task StopHostAsync()
    {
        Advertiser?.Dispose();
        Advertiser = null;
        if (Host is not null)
        {
            await Host.DisposeAsync();
            Host = null;
        }

        GuestInput = GamepadState.Neutral;
        Notify("Room closed.");
    }

    public async Task<RoomGuest> PairAsync(IPEndPoint endpoint, string roomId, string pin, string? fingerprint,
        CancellationToken token)
    {
        if (Guest is not null) throw new InvalidOperationException("Leave the current room first.");
        var guest = await RoomGuest.ConnectAsync(endpoint, roomId, Settings.GuestName, pin, fingerprint, token)
            .ConfigureAwait(true);
        Guest = guest;
        guest.Disconnected += (_, _) => Notify("The host connection closed.");
        Settings.LastJoinAddress = endpoint.Address.ToString();
        SaveSettings();
        StartGuestInput(guest);
        Notify($"Paired with {endpoint.Address}. Input slot {guest.InputSlot}.");
        return guest;
    }

    public void EnableKeyboardCapture()
    {
        if (Keys is not null) return;
        Keys = new GlobalKeyCapture();
        Keys.SetBoundKeys(Settings.Controls.Bindings.Values);
        Keys.Changed += (_, _) => Notify(silent: true);
        Notify("Guest keyboard capture is on for bound keys only.");
    }

    public void DisableKeyboardCapture()
    {
        Keys?.Dispose();
        Keys = null;
        Notify("Guest keyboard capture is off.");
    }

    private void StartGuestInput(RoomGuest guest)
    {
        if (Keys is not null) Keys.SetBoundKeys(Settings.Controls.Bindings.Values);
        padTimer.Tick -= GuestTick;
        padTimer.Tick += GuestTick;
    }

    private void GuestTick(object? sender, EventArgs e)
    {
        if (Guest is null || Keys is null) return;
        var state = Settings.Controls.Evaluate(new HashSet<string>(Keys.Snapshot(), StringComparer.Ordinal));
        Guest.Submit(state);
    }

    public async Task LeaveAsync()
    {
        padTimer.Tick -= GuestTick;
        DisableKeyboardCapture();
        if (Guest is not null)
        {
            await Guest.DisposeAsync();
            Guest = null;
        }

        Notify("Left the room.");
    }

    private void PollLocalPad()
    {
        var slots = XInputReader.ConnectedSlots();
        LocalPadSlot = slots.Count > 0 ? slots[0] : -1;
        if (LocalPadSlot >= 0 && XInputReader.TryRead(LocalPadSlot, out var state))
        {
            if (state != LocalPad) Notify(silent: true);
            LocalPad = state;
        }
        else if (LocalPad != GamepadState.Neutral)
        {
            LocalPad = GamepadState.Neutral;
            Notify(silent: true);
        }
    }

    /// <summary>Bytes that this adapter has transferred since the room opened. It is not WAN usage.</summary>
    public long AdapterBytesDelta()
    {
        var adapter = SelectedAdapter();
        if (adapter is null) return 0;
        return Math.Max(0, AdapterBytes(adapter.Address) - AdapterBytesAtStart);
    }

    private static long AdapterBytes(IPAddress address)
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                var properties = nic.GetIPProperties();
                if (!properties.UnicastAddresses.Any(unicast => unicast.Address.Equals(address))) continue;
                var stats = nic.GetIPv4Statistics();
                return stats.BytesReceived + stats.BytesSent;
            }
        }
        catch (NetworkInformationException) { }
        catch (InvalidOperationException) { }

        return 0;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        padTimer.Stop();
        padTimer.Dispose();
        Keys?.Dispose();
        Advertiser?.Dispose();
        StopProbe();
        Browser.Dispose();
        try
        {
            Host?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
            Guest?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException) { }
    }
}
