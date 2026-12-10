using PesConnector.Networking;
using PesConnector.Session;
using PesConnector.Settings;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class HostPage : PageBase
{
    private readonly TextBox roomName;
    private readonly ComboBox adapters = new DarkComboBox
    {
        Width = 280,
        AccessibleName = "Local adapter",
    };
    private readonly ComboBox profile = new DarkComboBox
    {
        Width = 380,
        AccessibleName = "Video profile",
    };
    private readonly Button startButton;
    private readonly Button stopButton;
    private readonly Label stateValue = Value("Room is not open");
    private readonly Label pinValue = new()
    {
        AutoSize = true,
        Font = new Font("Consolas", 22f, FontStyle.Bold),
        ForeColor = Theme.Cyan,
        Margin = new Padding(0, 2, 0, 6),
    };
    private readonly Label fingerprintValue = new()
    {
        AutoSize = true,
        Font = Theme.Mono,
        ForeColor = Theme.Text,
        Margin = new Padding(0, 0, 0, 6),
    };
    private readonly Label guestValue = Value("No guest");
    private readonly Label inputValue = Value("No input received");
    private readonly Label timingValue = Value("Not measured");
    private readonly Label discoveryValue = Value("Room is not advertised");
    private readonly Card guide = new("Match checklist",
        "What is done and what is still needed. Streaming and the game run in separate programs.");

    public HostPage(AppServices services)
        : base(services, "Host match lobby",
            "Open one private room on this PC. Approve one guest and share the PIN by voice, not in chat logs.")
    {
        roomName = Input(services.Settings.RoomName, 300);
        roomName.AccessibleName = "Room name";
        StretchToCardWidth(roomName);

        startButton = Primary("Open room");
        startButton.Click += async (_, _) => await ToggleHostAsync();
        stopButton = Ghost("Close room");
        stopButton.Enabled = false;
        stopButton.Click += async (_, _) => await StopAsync();

        profile.Items.AddRange(VideoProfileCatalog.All
            .Select(info => (object)$"{info.Label} — {info.Width}×{info.Height} {info.Fps} FPS · {info.TargetKbps / 1000.0:0.#} Mbps")
            .ToArray());
        profile.SelectedIndex = Array.FindIndex(VideoProfileCatalog.All, info => info.Profile == services.Settings.Profile);
        if (profile.SelectedIndex < 0) profile.SelectedIndex = 0;
        profile.SelectedIndexChanged += (_, _) =>
        {
            Services.Settings.Profile = VideoProfileCatalog.All[profile.SelectedIndex].Profile;
            Services.SaveSettings();
        };

        var room = new Card("Room", "The room carries controller state only. Video and audio use the approved streaming stack.");
        room.Controls.Add(KeyLabel("Room name"));
        room.Controls.Add(roomName);
        room.Controls.Add(KeyLabel("Local adapter"));
        room.Controls.Add(Row.Of(adapters, RefreshAdaptersButton()));
        room.Controls.Add(KeyLabel("Video profile (target, not measured)"));
        room.Controls.Add(profile);
        room.Controls.Add(Row.Of(startButton, stopButton));
        room.Controls.Add(stateValue);

        var pairing = new Card("Guest pairing", "The PIN and fingerprint are generated for this room and never uploaded.");
        pairing.Controls.Add(KeyLabel("Room PIN"));
        pairing.Controls.Add(pinValue);
        pairing.Controls.Add(KeyLabel("Certificate fingerprint"));
        pairing.Controls.Add(fingerprintValue);
        pairing.Controls.Add(KeyLabel("Approved guest"));
        pairing.Controls.Add(guestValue);

        var input = new Card("Guest input channel");
        input.Controls.Add(KeyLabel("Input"));
        input.Controls.Add(inputValue);
        input.Controls.Add(KeyLabel("Input arrival interval"));
        input.Controls.Add(timingValue);
        input.Controls.Add(Theme.MutedLabel(
            "Arrival interval is the time between accepted guest frames as they reach this host. "
            + "It is not input-to-display latency and not gameplay latency."));
        input.Controls.Add(Theme.MutedLabel(
            "Guest input is received and validated. No approved signed virtual pad backend is wired to the game yet, so it is not delivered to PES."));

        var discovery = new Card("Discovery", "A subnet broadcast announces this room while it is open.");
        discovery.Controls.Add(KeyLabel("Local advertisement"));
        discovery.Controls.Add(discoveryValue);
        discovery.Controls.Add(Theme.MutedLabel(
            "Broadcasts stay on this subnet. Do not forward ports or enable UPnP for a local match."));

        Stack.Controls.AddRange([guide, room, pairing, input, discovery]);
        services.Changed += (_, _) =>
        {
            if (Visible) RefreshPage();
        };
    }

    private Button RefreshAdaptersButton()
    {
        var button = Ghost("Refresh");
        button.Click += (_, _) =>
        {
            FillAdapters(force: true);
            Note("Adapter list refreshed.");
        };
        return button;
    }

    private void FillAdapters(bool force = false)
    {
        var list = Services.Adapters();
        var current = adapters.SelectedItem as LanAdapter;
        if (!force && current is not null && list.Any(adapter => adapter.Address.Equals(current.Address)))
        {
            adapters.Items.Clear();
            adapters.Items.AddRange(list.Cast<object>().ToArray());
            adapters.SelectedItem = list.First(adapter => adapter.Address.Equals(current.Address));
            return;
        }

        adapters.Items.Clear();
        adapters.Items.AddRange(list.Cast<object>().ToArray());
        var preferred = Services.SelectedAdapter();
        if (preferred is not null) adapters.SelectedItem = list.FirstOrDefault(a => a.Address.Equals(preferred.Address));
        if (adapters.SelectedIndex < 0 && adapters.Items.Count > 0) adapters.SelectedIndex = 0;
    }

    private async Task ToggleHostAsync()
    {
        if (Services.Host is not null)
        {
            await StopAsync();
            return;
        }

        var adapter = adapters.SelectedItem as LanAdapter;
        if (adapter is null)
        {
            Note("Select a local adapter first.", Theme.Warning);
            return;
        }

        var name = roomName.Text.Trim();
        if (name.Length == 0) name = "Local Room";
        Services.SelectAdapter(adapter);
        startButton.Enabled = false;
        try
        {
            await Services.StartHostAsync(DiscoveryProtocol.SanitizeName(name), CancellationToken.None);
            RefreshPage();
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or InvalidOperationException
                                       or ArgumentException)
        {
            Note($"The room did not open. {ex.Message}", Theme.Danger);
        }
        finally
        {
            startButton.Enabled = true;
        }
    }

    private async Task StopAsync()
    {
        startButton.Enabled = false;
        try
        {
            await Services.StopHostAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            Note($"The room did not close cleanly. {ex.Message}", Theme.Warning);
        }
        finally
        {
            startButton.Enabled = true;
            RefreshPage();
        }
    }

    protected override void RefreshPage()
    {
        FillAdapters();
        var host = Services.Host;
        var open = host is not null;
        FillGuide(guide, Session.MatchGuide.ForHost(new Session.MatchFacts(
            open,
            host?.State == RoomState.Connected,
            Platform.LocalComponents.Sunshine(),
            false,
            Platform.LocalComponents.PadService(),
            Services.SelectedAdapter()?.Address.ToString())));

        startButton.Text = open ? "Room open" : "Open room";
        startButton.Enabled = !open;
        stopButton.Enabled = open;
        roomName.Enabled = !open;
        adapters.Enabled = !open;
        profile.Enabled = !open;

        if (!open)
        {
            stateValue.Text = "Room is not open";
            stateValue.ForeColor = Theme.Muted;
            pinValue.Text = "— — —";
            fingerprintValue.Text = "—";
            guestValue.Text = "No guest";
            inputValue.Text = "No input received";
            timingValue.Text = "Not measured";
            timingValue.ForeColor = Theme.Muted;
            discoveryValue.Text = "Room is not advertised";
            return;
        }

        stateValue.Text = host!.State switch
        {
            RoomState.Connected => $"Paired. {host.GuestName} controls input slot 1.",
            RoomState.Listening => host.Status,
            _ => "Room is closing",
        };
        stateValue.ForeColor = host.State == RoomState.Connected ? Theme.Success : Theme.Text;

        pinValue.Text = $"{host.Pin[..3]} {host.Pin[3..]}";
        fingerprintValue.Text = DiscoveryProtocol.ShortFingerprint(host.Fingerprint);
        guestValue.Text = host.GuestName is null
            ? $"Waiting. Tell your friend: address {Services.SelectedAdapter()?.Address} and PIN {host.Pin}."
            : $"{host.GuestName} at {host.GuestAddress} · connected {host.ConnectedAt:HH:mm:ss}";
        inputValue.Text = host.FramesReceived == 0
            ? "No input frame received yet."
            : $"{host.FramesReceived} frames received, {host.FramesDropped} dropped. Last {host.LastInputAt:HH:mm:ss}."
            + $" Delivery path: {host.PadBackend.Name}.";

        var timing = host.FrameTiming;
        timingValue.Text = timing.IsMeasured
            ? $"Median {timing.MedianMs:0.0} ms · p95 {timing.P95Ms:0.0} ms · longest gap {timing.MaxMs:0.0} ms "
              + $"over {timing.Samples} intervals."
            : "Not measured. Too few guest frames have arrived.";
        timingValue.ForeColor = timing.IsMeasured ? Theme.Text : Theme.Muted;
        discoveryValue.Text = Services.Advertiser is null
            ? "Not advertised. Share the address and PIN manually."
            : $"Advertised every 2 s on {Services.SelectedAdapter()?.Address}. Found by guests on this subnet only.";
    }
}
