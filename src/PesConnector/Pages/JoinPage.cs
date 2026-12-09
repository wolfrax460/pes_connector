using System.Net;
using PesConnector.Networking;
using PesConnector.Settings;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class JoinPage : PageBase
{
    private readonly ListView rooms = new()
    {
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        Height = 96,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Theme.SurfaceDeep,
        ForeColor = Theme.Text,
        Font = Theme.Small,
        AccessibleName = "Nearby rooms",
    };
    private readonly TextBox manualAddress;
    private readonly TextBox pin;
    private readonly Button pairButton;
    private readonly Button leaveButton;
    private readonly CheckBox captureKeys = new()
    {
        Text = "Send guest keyboard as player 2 pad",
        AccessibleName = "Send guest keyboard as player two pad",
        AutoSize = true,
        ForeColor = Theme.Text,
        BackColor = Color.Transparent,
        Margin = new Padding(0, 4, 0, 4),
    };
    private readonly Label stateValue = Value("Not paired");
    private readonly Label metricsValue = Value("No session");
    private readonly Label manualValue = Value("Discover a room, or enter the host address and PIN.");
    private readonly System.Windows.Forms.Timer refresh = new() { Interval = 1000 };

    public JoinPage(AppServices services)
        : base(services, "Join match",
            "One guest per room. The host accepts a single PIN this session.")
    {
        rooms.Columns.Add("Room", 210);
        rooms.Columns.Add("Host", 160);
        rooms.Columns.Add("Address", 150);
        rooms.Columns.Add("Players", 80);
        StretchToCardWidth(rooms);

        manualAddress = Input(services.Settings.LastJoinAddress ?? string.Empty, 170);
        manualAddress.PlaceholderText = "192.168.1.10";
        manualAddress.AccessibleName = "Host IPv4 address";
        pin = Input(string.Empty, 110);
        pin.PlaceholderText = "6 digits";
        pin.MaxLength = 8;
        pin.AccessibleName = "Room PIN";

        pairButton = Primary("Pair with room");
        pairButton.Click += async (_, _) => await PairAsync();
        leaveButton = Ghost("Leave room");
        leaveButton.Enabled = false;
        leaveButton.Click += async (_, _) => await LeaveAsync();

        var refreshButton = Ghost("Refresh list");
        refreshButton.Click += (_, _) =>
        {
            RefreshRooms();
            Note("Nearby rooms refreshed.");
        };

        var discoveryCard = new Card("Nearby rooms", "Rooms announce every 2 s and expire after 6 s without an update.");
        discoveryCard.Controls.Add(rooms);
        discoveryCard.Controls.Add(Row.Of(refreshButton));

        var manualCard = new Card("Manual connection", "Use this when discovery is blocked by the firewall or the subnet.");
        manualCard.Controls.Add(KeyLabel("Host IPv4 address"));
        manualCard.Controls.Add(manualAddress);
        manualCard.Controls.Add(KeyLabel("Room PIN"));
        manualCard.Controls.Add(pin);
        manualCard.Controls.Add(Row.Of(pairButton, leaveButton));
        manualCard.Controls.Add(manualValue);

        var stateCard = new Card("Connection");
        stateCard.Controls.Add(KeyLabel("State"));
        stateCard.Controls.Add(stateValue);
        stateCard.Controls.Add(KeyLabel("Measured values"));
        stateCard.Controls.Add(metricsValue);
        stateCard.Controls.Add(captureKeys);
        stateCard.Controls.Add(Theme.MutedLabel(
            "Capture reads only the keys bound in Controllers, on this PC, while the room is open. It never stores text and never sends keystrokes."));

        Stack.Controls.AddRange([discoveryCard, manualCard, stateCard]);
        captureKeys.CheckedChanged += (_, _) => ToggleCapture();
        refresh.Tick += (_, _) => RefreshRooms();
        refresh.Start();
        services.Changed += (_, _) =>
        {
            if (Visible) RefreshPage();
        };
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        refresh.Enabled = Visible;
    }

    private void RefreshRooms()
    {
        var selected = rooms.SelectedItems.Count > 0 ? rooms.SelectedItems[0].Tag as RoomAnnouncement : null;
        var current = Services.Browser.Rooms();
        rooms.BeginUpdate();
        rooms.Items.Clear();
        foreach (var room in current)
        {
            var item = new ListViewItem(new[]
            {
                room.RoomName,
                room.HostName,
                $"{room.HostAddress}:{room.SessionPort}",
                $"{room.Players}/{room.MaxPlayers}",
            })
            {
                Tag = room,
            };
            if (selected is not null && selected.RoomId == room.RoomId) item.Selected = true;
            rooms.Items.Add(item);
        }

        rooms.EndUpdate();
        if (current.Count == 0)
            manualValue.Text = "No room found. Ask the host to open a room, then refresh or use the address.";
        else
            manualValue.Text = $"{current.Count} room(s) on this subnet. Select one, or enter a manual address.";
    }

    private async Task PairAsync()
    {
        var host = Services.Host;
        if (host is not null)
        {
            Note("This PC is hosting. Close the room before joining.", Theme.Warning);
            return;
        }

        if (Services.Guest is not null)
        {
            Note("You are already paired. Leave the room first.", Theme.Warning);
            return;
        }

        var room = rooms.SelectedItems.Count > 0 ? rooms.SelectedItems[0].Tag as RoomAnnouncement : null;
        IPEndPoint endpoint;
        string roomId;
        string? fingerprint;
        if (room is not null && string.IsNullOrWhiteSpace(manualAddress.Text))
        {
            endpoint = new IPEndPoint(room.HostAddress, room.SessionPort);
            roomId = room.RoomId;
            fingerprint = room.Fingerprint;
        }
        else
        {
            if (!LanAddressing.TryParseAddress(manualAddress.Text, out var address) || address is null)
            {
                Note("Enter a private, link-local or loopback IPv4 address.", Theme.Warning);
                return;
            }

            endpoint = new IPEndPoint(address, Session.RoomHost.DefaultPort);
            roomId = Session.SessionProtocol.WildcardRoomId;
            fingerprint = null;
        }

        if (pin.Text.Trim().Length < 4)
        {
            Note("Enter the room PIN shown on the host.", Theme.Warning);
            return;
        }

        pairButton.Enabled = false;
        stateValue.Text = "Pairing…";
        stateValue.ForeColor = Theme.Text;
        try
        {
            var guest = await Services.PairAsync(endpoint, roomId, pin.Text.Trim(), fingerprint, CancellationToken.None);
            pin.Text = string.Empty;
            stateValue.Text = fingerprint is null
                ? "Paired without a discovered fingerprint. Compare the host fingerprint by voice."
                : "Paired with the discovered room.";
            stateValue.ForeColor = Theme.Success;
            Note($"Paired. Control round trip is measured once per second. Slot {guest.InputSlot}.");
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or System.Security.Authentication.AuthenticationException
                                       or InvalidOperationException or TimeoutException or OperationCanceledException)
        {
            stateValue.Text = "Not paired";
            stateValue.ForeColor = Theme.Danger;
            Note($"Pairing failed. {ex.Message}", Theme.Danger);
        }
        finally
        {
            pairButton.Enabled = true;
            RefreshPage();
        }
    }

    private async Task LeaveAsync()
    {
        captureKeys.Checked = false;
        leaveButton.Enabled = false;
        try
        {
            await Services.LeaveAsync();
            stateValue.Text = "Not paired";
            stateValue.ForeColor = Theme.Muted;
        }
        finally
        {
            RefreshPage();
        }
    }

    private void ToggleCapture()
    {
        try
        {
            if (captureKeys.Checked)
            {
                if (Services.Guest is null)
                {
                    captureKeys.Checked = false;
                    Note("Pair with a room before sending guest keyboard input.", Theme.Warning);
                    return;
                }

                Services.EnableKeyboardCapture();
                Note("Keyboard capture is on for bound keys. It stops when you leave the room.");
            }
            else
            {
                Services.DisableKeyboardCapture();
                Note("Keyboard capture is off.");
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            captureKeys.Checked = false;
            Note($"Keyboard capture is unavailable. {ex.Message}", Theme.Danger);
        }
    }

    protected override void RefreshPage()
    {
        var guest = Services.Guest;
        leaveButton.Enabled = guest is not null;
        pairButton.Enabled = guest is null;
        captureKeys.Enabled = guest is not null;

        if (guest is null)
        {
            stateValue.Text = "Not paired";
            stateValue.ForeColor = Theme.Muted;
            metricsValue.Text = "No session. No latency value has been measured.";
            return;
        }

        stateValue.Text = guest.IsConnected
            ? $"Paired with the host at {guest.HostEndPoint}. Slot {guest.InputSlot}."
            : "The host connection closed.";
        stateValue.ForeColor = guest.IsConnected ? Theme.Success : Theme.Warning;
        var rtt = guest.RoundTripMs;
        metricsValue.Text =
            $"{(rtt is null ? "Control round trip not measured yet" : $"Control round trip {rtt:F1} ms")} · "
            + $"frames sent {guest.FramesSent}, dropped {guest.FramesDropped}.";
    }
}
