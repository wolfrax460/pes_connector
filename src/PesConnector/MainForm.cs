using System.Net;
using System.Drawing;

namespace PesConnector;

internal sealed class MainForm : Form
{
    private readonly ComboBox addresses = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private readonly TextBox guestAddress = new() { Width = 210, PlaceholderText = "Host IPv4 address" };
    private readonly Label hostStatus = new() { AutoSize = true, Text = "Not hosting" };
    private readonly Label guestStatus = new() { AutoSize = true, Text = "Not connected" };
    private readonly Label gameStatus = new() { AutoSize = true, Text = "Game not selected (host only)" };
    private readonly Button hostButton = new() { Text = "Start LAN probe", AutoSize = true };
    private readonly Button checkButton = new() { Text = "Test connection", AutoSize = true };
    private readonly CancellationTokenSource closing = new();
    private LanProbe? host;

    public MainForm()
    {
        Text = "PES Connector | Phase 1 prototype";
        MinimumSize = new Size(640, 540);
        Size = new Size(820, 620);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(12, 24, 40);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 11);

        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(24) };
        Controls.Add(panel);
        panel.Controls.Add(new Label { Text = "PES CONNECTOR", AutoSize = true,
            Font = new Font("Segoe UI", 25, FontStyle.Bold), ForeColor = Color.DeepSkyBlue });
        panel.Controls.Add(new Label { AutoSize = true, Text = "LAN diagnostic prototype • Gameplay integration not yet available" });
        panel.Controls.Add(new Label { AutoSize = true, Text = "HOST | Select the adapter connected to your friend" });
        var refresh = new Button { Text = "Refresh adapters", AutoSize = true };
        refresh.Click += (_, _) => RefreshAddresses();
        panel.Controls.Add(Row(addresses, refresh, hostButton));
        panel.Controls.Add(hostStatus);
        panel.Controls.Add(new Label { AutoSize = true, Text = "JOIN | Enter the host address and test the connection" });
        panel.Controls.Add(Row(guestAddress, checkButton));
        panel.Controls.Add(guestStatus);
        panel.Controls.Add(new Label { AutoSize = true, Text = "GAME | Select PES2017.exe on the host (no files changed)" });
        var selectGame = new Button { Text = "Select game executable", AutoSize = true };
        selectGame.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "PES executable (PES2017.exe)|PES2017.exe|Executables (*.exe)|*.exe" };
            if (picker.ShowDialog(this) == DialogResult.OK)
                gameStatus.Text = "Selected: " + Path.GetFileName(picker.FileName) + " (compatibility unverified)";
        };
        panel.Controls.Add(Row(selectGame, gameStatus));
        panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(720, 0),
            Text = "Next: manually pair Sunshine and Moonlight on an isolated network. This probe does not stream video, send controller input, measure internet usage, or authenticate players." });
        hostButton.Click += (_, _) => ToggleHost();
        checkButton.Click += async (_, _) => await CheckConnection();
        FormClosing += (_, _) => { closing.Cancel(); host?.Dispose(); };
        RefreshAddresses();
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(720, 0) };
        foreach (var c in controls)
        {
            if (c is Button b) { b.BackColor = Color.FromArgb(24, 86, 157); b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat; }
            row.Controls.Add(c);
        }
        return row;
    }

    private void RefreshAddresses()
    {
        if (host != null) return;
        addresses.Items.Clear();
        foreach (var address in LanProbe.Addresses()) addresses.Items.Add(address);
        if (addresses.Items.Count > 0) addresses.SelectedIndex = 0;
        hostStatus.Text = addresses.Items.Count == 0 ? "No private IPv4 adapter found" : "Not hosting";
    }

    private void ToggleHost()
    {
        if (host != null)
        {
            host.Dispose(); host = null; addresses.Enabled = true;
            hostButton.Text = "Start LAN probe"; hostStatus.Text = "Not hosting"; return;
        }
        if (addresses.SelectedItem is not IPAddress address) { hostStatus.Text = "Select a local adapter first."; return; }
        try
        {
            host = new LanProbe(address);
            addresses.Enabled = false;
            hostButton.Text = "Stop LAN probe";
            hostStatus.Text = $"Probe listening at {address}:{LanProbe.Port} (not a game room)";
        }
        catch (Exception ex) { hostStatus.Text = "Cannot start: " + ex.Message; }
    }

    private async Task CheckConnection()
    {
        if (!IPAddress.TryParse(guestAddress.Text.Trim(), out var address) || !LanProbe.IsLocal(address))
        { guestStatus.Text = "Enter a private or link-local IPv4 address."; return; }
        checkButton.Enabled = false;
        guestStatus.Text = "Testing...";
        try
        {
            var ms = await LanProbe.CheckAsync(address, closing.Token);
            if (!IsDisposed) guestStatus.Text = $"Probe reachable • TCP request/reply: {ms:F1} ms (not gameplay latency)";
        }
        catch (Exception ex) { if (!IsDisposed) guestStatus.Text = "Probe failed: " + ex.Message; }
        finally { if (!IsDisposed) checkButton.Enabled = true; }
    }
}
