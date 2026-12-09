using System.Net;
using PesConnector.Networking;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class NetworkPage : PageBase
{
    private readonly ListView adapters = new()
    {
        View = View.Details,
        FullRowSelect = true,
        Height = 118,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Theme.SurfaceDeep,
        ForeColor = Theme.Text,
        Font = Theme.Small,
        AccessibleName = "Local adapters",
    };
    private readonly TextBox target;
    private readonly Button probeButton;
    private readonly Label probeValue = Value("No probe measured");
    private readonly Label sessionValue = Value("No session");
    private readonly Label timingValue = Value("Not measured");
    private readonly Label integrityValue = Value("Not checked");
    private readonly Label probeStateValue = Value("Diagnostic probe is not running");

    public NetworkPage(AppServices services)
        : base(services, "Network status",
            "Only measured values are shown. A probe round trip is not gameplay latency.")
    {
        adapters.Columns.Add("Address", 170);
        adapters.Columns.Add("Prefix", 70);
        adapters.Columns.Add("Interface", 420);
        adapters.Columns.Add("Selected", 110);
        StretchToCardWidth(adapters);

        var refresh = Ghost("Refresh adapters");
        refresh.Click += (_, _) =>
        {
            RefreshAdapters();
            Note("Adapter list refreshed.");
        };

        var adapterCard = new Card("Local adapters", "Private, link-local and loopback IPv4 only. Wi-Fi, Ethernet and hotspot are all valid.");
        adapterCard.Controls.Add(adapters);
        adapterCard.Controls.Add(Row.Of(refresh));

        var probeToggle = Primary("Start diagnostic probe");
        probeToggle.Click += (_, _) => ToggleProbe(probeToggle);
        var adapterRow = Row.Of(probeToggle);
        adapterCard.Controls.Add(adapterRow);
        adapterCard.Controls.Add(probeStateValue);
        adapterCard.Controls.Add(Theme.MutedLabel(
            "Port 42717. The probe is unauthenticated diagnostics for a trusted, isolated LAN. Stop it when the test ends."));

        target = Input(services.Settings.LastJoinAddress ?? string.Empty, 170);
        target.PlaceholderText = "Host IPv4 address";
        target.AccessibleName = "Probe target address";
        probeButton = Primary("Run probe");
        probeButton.Click += async (_, _) => await RunProbeAsync();

        var probeCard = new Card("Diagnostic round trip", "Measures a fixed request and reply over TCP. It proves reachability and a rough time, nothing else.");
        probeCard.Controls.Add(Row.Of(target, probeButton));
        probeCard.Controls.Add(probeValue);

        var sessionCard = new Card("This session");
        sessionCard.Controls.Add(sessionValue);
        sessionCard.Controls.Add(KeyLabel("Input arrival interval"));
        sessionCard.Controls.Add(timingValue);
        sessionCard.Controls.Add(Theme.MutedLabel(
            "Arrival interval is measured on the host, between accepted guest frames. "
            + "It is not input-to-display latency and not gameplay latency."));
        sessionCard.Controls.Add(Theme.MutedLabel(
            "Adapter bytes cover all local traffic on the adapter from the moment the room opened. They are not WAN usage."));
        var integrityRow = Row.Of(KeyLabel("WAN isolation"), integrityValue);
        sessionCard.Controls.Add(integrityRow);

        var isolation = new Card("Isolation checklist", "This app cannot prove that WAN is absent. Check it yourself on both PCs.");
        isolation.Controls.Add(Theme.MutedLabel(
            "1. Unplug the router uplink, or use a switch with no gateway.\n"
            + "2. Leave the test link without a default gateway. Check IPv4 and IPv6 routes.\n"
            + "3. Keep Windows Firewall on. Allow only the test peer on ports 42717-42719.\n"
            + "4. Keep UPnP and port forwarding off. Do not enable any relay.\n"
            + "5. Confirm no other route, VPN or hotspot carries traffic during the match."));

        Stack.Controls.AddRange([adapterCard, probeCard, sessionCard, isolation]);
        services.Changed += (_, _) =>
        {
            if (Visible) RefreshPage();
        };
    }

    private void ToggleProbe(Button button)
    {
        try
        {
            if (Services.Probe is not null)
            {
                Services.StopProbe();
                button.Text = "Start diagnostic probe";
                Note("Diagnostic probe stopped.");
            }
            else
            {
                var adapter = Services.SelectedAdapter()
                    ?? throw new InvalidOperationException("No local adapter is available.");
                Services.StartProbe(adapter);
                button.Text = "Stop diagnostic probe";
                Note($"Probe listening on {adapter.Address}:{LanProbe.Port}.");
            }
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or InvalidOperationException
                                       or ArgumentException)
        {
            Note($"The probe did not start. {ex.Message}", Theme.Danger);
        }

        RefreshPage();
    }

    private async Task RunProbeAsync()
    {
        if (!LanAddressing.TryParseAddress(target.Text, out var address) || address is null)
        {
            Note("Enter a private, link-local or loopback IPv4 address.", Theme.Warning);
            return;
        }

        probeButton.Enabled = false;
        probeValue.Text = "Measuring…";
        try
        {
            var milliseconds = await Services.TestProbeAsync(address, CancellationToken.None);
            probeValue.Text =
                $"{milliseconds:F1} ms to {address} at {Services.ProbeMeasuredAt:HH:mm:ss}. Diagnostic TCP round trip only.";
            probeValue.ForeColor = Theme.Text;
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or System.Net.Sockets.SocketException
                                       or ArgumentException or IOException)
        {
            probeValue.Text = $"No result. {ex.Message}";
            probeValue.ForeColor = Theme.Danger;
        }
        finally
        {
            probeButton.Enabled = true;
            RefreshPage();
        }
    }

    private void RefreshAdapters()
    {
        adapters.BeginUpdate();
        adapters.Items.Clear();
        var selected = Services.SelectedAdapter();
        foreach (var adapter in Services.Adapters())
        {
            var item = new ListViewItem(new[]
            {
                adapter.Address.ToString(),
                "/" + adapter.PrefixLength,
                adapter.Name,
                adapter.Address.Equals(selected?.Address) ? "selected" : "—",
            });
            if (adapter.Address.Equals(selected?.Address)) item.Selected = true;
            adapters.Items.Add(item);
        }

        adapters.EndUpdate();
    }

    protected override void RefreshPage()
    {
        RefreshAdapters();

        probeStateValue.Text = Services.Probe is null
            ? "Diagnostic probe is not running"
            : "Probe listening. Stop it when the test ends.";
        probeStateValue.ForeColor = Services.Probe is null ? Theme.Muted : Theme.Success;

        probeValue.Text = Services.ProbeRoundTripMs is { } rtt && Services.ProbeTarget is not null
            ? $"{rtt:F1} ms to {Services.ProbeTarget} at {Services.ProbeMeasuredAt:HH:mm:ss}. Diagnostic TCP round trip only."
            : "No probe measured";

        var host = Services.Host;
        var guest = Services.Guest;
        if (host is not null)
        {
            sessionValue.Text =
                $"Host room {host.RoomId} on port {host.Port}. {host.State}. "
                + $"Guest input frames {host.FramesReceived}, dropped {host.FramesDropped}, "
                + $"adapter bytes since open {Services.AdapterBytesDelta():N0}.";

            var timing = host.FrameTiming;
            timingValue.Text = timing.IsMeasured
                ? $"Median {timing.MedianMs:0.0} ms · p95 {timing.P95Ms:0.0} ms · longest gap {timing.MaxMs:0.0} ms "
                  + $"over {timing.Samples} intervals."
                : "Not measured. Too few guest frames have arrived.";
            timingValue.ForeColor = timing.IsMeasured ? Theme.Text : Theme.Muted;
        }
        else if (guest is not null)
        {
            sessionValue.Text =
                $"Guest paired to {guest.HostEndPoint}. Control round trip "
                + (guest.RoundTripMs is { } ms ? $"{ms:F1} ms" : "not measured yet")
                + $". Frames sent {guest.FramesSent}, dropped {guest.FramesDropped}.";
            timingValue.Text = "Not measured here. The host measures guest input arrival.";
            timingValue.ForeColor = Theme.Muted;
        }
        else
        {
            sessionValue.Text = "No session. No latency value has been measured.";
            timingValue.Text = "Not measured. No guest input has arrived on this PC.";
            timingValue.ForeColor = Theme.Muted;
        }

        if (Services.Browser.Rooms().Count > 0)
            integrityValue.Text = $"{Services.Browser.Rooms().Count} room(s) visible on this subnet";
    }
}
