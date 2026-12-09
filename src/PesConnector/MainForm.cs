using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PesConnector;

internal sealed class MainForm : Form
{
    private readonly ComboBox addresses = new()
    {
        AccessibleName = "Local adapter IPv4 address",
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 210,
    };
    private readonly TextBox guestAddress = new()
    {
        AccessibleName = "Host IPv4 address",
        Width = 210,
        PlaceholderText = "Host IPv4 address",
    };
    private readonly Label hostStatus = new() { AutoSize = true, Text = "Not hosting" };
    private readonly Label guestStatus = new() { AutoSize = true, Text = "Not connected" };
    private readonly Label gameStatus = new()
    {
        AutoSize = true,
        Text = "Game not selected (host only)",
        UseMnemonic = false,
    };
    private readonly Button refreshButton = CreateButton("Refresh adapters");
    private readonly Button hostButton = CreateButton("Start LAN probe");
    private readonly Button checkButton = CreateButton("Test connection");
    private readonly Font bodyFont = new("Segoe UI", 11);
    private readonly Font titleFont = new("Segoe UI", 25, FontStyle.Bold);
    private readonly CancellationTokenSource lifetime = new();
    private LanProbe? host;
    private bool releasingResources;

    public MainForm()
    {
        Text = "PES Connector | Phase 1 prototype";
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(360, 320);
        ClientSize = new Size(720, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(12, 24, 40);
        ForeColor = Color.White;
        Font = bodyFont;

        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(20),
        };
        var selectGame = CreateButton("Select game executable");
        var title = new Label
        {
            Text = "PES Connector",
            AutoSize = true,
            Font = titleFont,
            ForeColor = Color.DeepSkyBlue,
        };
        panel.Controls.AddRange([
            title,
            Heading("Host", "Choose an IPv4 address on the test LAN."),
            Row(addresses, refreshButton, hostButton),
            hostStatus,
            Heading("Join", "Enter the host’s IPv4 address to test reachability."),
            Row(guestAddress, checkButton),
            guestStatus,
            Heading("Game", "Select a game executable on the host."),
            Row(selectGame),
            gameStatus,
            new Label
            {
                AutoSize = true,
                Text = "Diagnostics only. Use Sunshine and Moonlight separately for the isolated test.",
                Margin = new Padding(3, 16, 3, 3),
            },
        ]);
        panel.ClientSizeChanged += (_, _) => FitToPanel(panel);
        Controls.Add(panel);
        FitToPanel(panel);

        refreshButton.Click += (_, _) => RefreshAddresses();
        hostButton.Click += (_, _) => ToggleHost();
        checkButton.Click += async (_, _) => await CheckConnection();
        guestAddress.TextChanged += (_, _) => guestStatus.Text = "Not connected";
        selectGame.Click += (_, _) => SelectGame();
        RefreshAddresses();
    }

    private static Button CreateButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        BackColor = Color.FromArgb(24, 86, 157),
        ForeColor = Color.White,
        FlatStyle = FlatStyle.Flat,
    };

    private static Label Heading(string name, string instructions) => new()
    {
        Text = $"{name} · {instructions}",
        AutoSize = true,
        ForeColor = Color.LightSkyBlue,
        Margin = new Padding(3, 12, 3, 3),
    };

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = Padding.Empty,
        };
        row.Controls.AddRange(controls);
        return row;
    }

    private static void FitToPanel(FlowLayoutPanel panel)
    {
        var width = panel.ClientSize.Width - panel.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth;
        panel.SuspendLayout();
        foreach (Control control in panel.Controls)
            control.MaximumSize = new Size(Math.Max(1, width - control.Margin.Horizontal), 0);
        panel.ResumeLayout();
    }

    private void SelectGame()
    {
        using var picker = new OpenFileDialog
        {
            Title = "Select game executable",
            Filter = "PES 2017 game files|PES2017.exe;FC 2026.exe|Executables (*.exe)|*.exe",
            CheckFileExists = true,
            RestoreDirectory = true,
            AddToRecent = false,
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;

        var filename = Path.GetFileName(picker.FileName);
        if (!Path.GetExtension(filename).Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            gameStatus.Text = "Select a file with an .exe extension.";
            return;
        }

        gameStatus.Text = $"Selected: {filename} (compatibility unverified)";
    }

    private void RefreshAddresses()
    {
        var previous = addresses.SelectedItem;
        addresses.Items.Clear();
        hostButton.Enabled = false;
        try
        {
            var current = LanProbe.Addresses();
            addresses.Items.AddRange(current);
            if (current.Length > 0)
            {
                addresses.SelectedItem = previous;
                if (addresses.SelectedIndex < 0)
                    addresses.SelectedIndex = 0;
                hostButton.Enabled = true;
            }
            hostStatus.Text = current.Length == 0 ? "No eligible IPv4 adapter found" : "Not hosting";
        }
        catch (NetworkInformationException)
        {
            hostStatus.Text = "Could not read network adapters. Try refreshing.";
        }
    }

    private void ToggleHost()
    {
        if (host is not null)
        {
            StopHost();
            return;
        }

        if (addresses.SelectedItem is not IPAddress address)
        {
            hostStatus.Text = "Select a local adapter first.";
            return;
        }

        try
        {
            host = new LanProbe(address);
            addresses.Enabled = false;
            refreshButton.Enabled = false;
            hostButton.Text = "Stop LAN probe";
            hostStatus.Text = $"Diagnostic probe listening at {address}:{LanProbe.Port}";
            _ = ObserveListenerAsync(host);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or
                                    NetworkInformationException or SocketException)
        {
            hostStatus.Text = $"Cannot start probe. {ex.Message}";
        }
    }

    private void StopHost()
    {
        host?.Dispose();
        host = null;
        addresses.Enabled = true;
        refreshButton.Enabled = true;
        hostButton.Text = "Start LAN probe";
        RefreshAddresses();
    }

    private async Task ObserveListenerAsync(LanProbe listener)
    {
        await listener.Completion;
        if (releasingResources || host != listener)
            return;

        StopHost();
        hostStatus.Text = "The diagnostic listener stopped. Start it again to retest.";
    }

    private async Task CheckConnection()
    {
        if (!LanProbe.TryParseAddress(guestAddress.Text, out var address))
        {
            guestStatus.Text = "Enter a private, link-local or loopback IPv4 address.";
            return;
        }

        guestAddress.Enabled = false;
        checkButton.Enabled = false;
        guestStatus.Text = "Testing…";
        try
        {
            var milliseconds = await LanProbe.CheckAsync(address, lifetime.Token);
            if (!releasingResources)
                guestStatus.Text = $"Diagnostic TCP round trip: {milliseconds:F1} ms";
        }
        catch (OperationCanceledException) when (releasingResources) { }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or TimeoutException or
                                    NetworkInformationException or SocketException or IOException)
        {
            if (!releasingResources)
                guestStatus.Text = $"Probe failed. {ex.Message}";
        }
        finally
        {
            if (!releasingResources)
            {
                guestAddress.Enabled = true;
                checkButton.Enabled = true;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        var release = disposing && !releasingResources;
        if (release)
        {
            releasingResources = true;
            lifetime.Cancel();
            host?.Dispose();
            lifetime.Dispose();
        }

        base.Dispose(disposing);

        if (release)
        {
            titleFont.Dispose();
            bodyFont.Dispose();
        }
    }
}
