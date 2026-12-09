using System.Drawing.Drawing2D;
using PesConnector.Networking;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class HomePage : PageBase
{
    private readonly Action<string> navigate;
    private readonly HeroPanel hero = new() { Height = 148, Margin = new Padding(0, 0, 0, 12) };
    private readonly Label adapterValue = Value("Unavailable");
    private readonly Label probeValue = Value("Not running");
    private readonly Label gameValue = Value("No game selected");
    private readonly Label metricsValue = Value("No session");

    public HomePage(AppServices services, Action<string> navigate)
        : base(services, "Home",
            "Two computers, one authorized Exhibition match, no internet bundle.")
    {
        this.navigate = navigate;

        var hostButton = Primary("Host a match");
        hostButton.Click += (_, _) => this.navigate("host");
        var joinButton = Ghost("Join a match");
        joinButton.Click += (_, _) => this.navigate("join");
        var setupButton = Ghost("Game setup");
        setupButton.Click += (_, _) => this.navigate("setup");

        var start = new Card("Start", "The host runs the authorized game. The guest needs no game copy.");
        start.Controls.Add(Row.Of(hostButton, joinButton, setupButton));
        start.Controls.Add(Theme.MutedLabel(
            "Video and audio use a separate, approved Sunshine and Moonlight install. This app carries the private input room."));

        var network = new Card("Local network status");
        network.Controls.Add(KeyLabel("Adapters on this PC"));
        network.Controls.Add(adapterValue);
        network.Controls.Add(KeyLabel("Diagnostic probe"));
        network.Controls.Add(probeValue);
        var networkButton = Ghost("Open network status");
        networkButton.Click += (_, _) => this.navigate("network");
        network.Controls.Add(Row.Of(networkButton));

        var game = new Card("Game compatibility");
        game.Controls.Add(KeyLabel("Selected executable"));
        game.Controls.Add(gameValue);
        game.Controls.Add(Theme.MutedLabel(
            "Patch release, data pack and provenance stay unverified. This app never patches or launches unknown binaries."));
        var gameButton = Ghost("Open game setup");
        gameButton.Click += (_, _) => this.navigate("setup");
        game.Controls.Add(Row.Of(gameButton));

        var metrics = new Card("Connection metrics");
        metrics.Controls.Add(KeyLabel("Measured values only"));
        metrics.Controls.Add(metricsValue);
        var metricsButton = Ghost("Open network status");
        metricsButton.Click += (_, _) => this.navigate("network");
        metrics.Controls.Add(Row.Of(metricsButton));

        Stack.Controls.AddRange([hero, start, network, game, metrics]);
    }

    protected override void RefreshPage()
    {
        var adapters = Services.Adapters();
        adapterValue.Text = adapters.Length == 0
            ? "No eligible IPv4 adapter found"
            : $"{adapters.Length} eligible: {string.Join(", ", adapters.Select(adapter => adapter.Address))}";
        adapterValue.ForeColor = adapters.Length == 0 ? Theme.Warning : Theme.Text;

        probeValue.Text = Services.Probe is null
            ? "Diagnostic probe is not running"
            : $"Listening on port {LanProbe.Port}. This is not a game room.";

        var game = Services.Game;
        gameValue.Text = game.Exists
            ? $"{game.FileName} · compatibility {game.Compatibility}"
            : game.FileName;
        gameValue.ForeColor = game.Exists ? Theme.Text : Theme.Muted;

        var host = Services.Host;
        var guest = Services.Guest;
        if (host is not null)
        {
            metricsValue.Text = host.State == Session.RoomState.Connected
                ? $"Host room open, paired with {host.GuestName}. Input frames {host.FramesReceived}."
                : $"Host room open, waiting for a guest. Room {host.RoomId}.";
        }
        else if (guest is not null)
        {
            metricsValue.Text = guest.RoundTripMs is { } rtt
                ? $"Paired to host. Control round trip {rtt:F1} ms. Frames sent {guest.FramesSent}."
                : "Paired to host. Round trip is not measured yet.";
        }
        else if (Services.ProbeRoundTripMs is { } probeRtt)
        {
            metricsValue.Text =
                $"Last diagnostic TCP round trip: {probeRtt:F1} ms to {Services.ProbeTarget}. Not gameplay latency.";
        }
        else
        {
            metricsValue.Text = "No session. No latency value has been measured.";
        }

        hero.Animate = !Services.Settings.ReducedMotion;
        hero.Invalidate();
    }
}

/// <summary>Simple drawn pitch and headline. Vector only, no downloaded assets.</summary>
internal sealed class HeroPanel : Control
{
    private static readonly Font displayFont = new("Segoe UI", 19f, FontStyle.Bold);
    private static readonly Font bodyFont = new("Segoe UI", 9.75f);
    private static readonly Font tagFont = new("Segoe UI", 8.75f, FontStyle.Bold);
    private float pulse;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Animate { get; set; } = true;

    public HeroPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Theme.Pitch;
        Margin = new Padding(0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var turf = new LinearGradientBrush(ClientRectangle, ColorTranslator.FromHtml("#175E44"),
            ColorTranslator.FromHtml("#0E3E2E"), 90f);
        g.FillRectangle(turf, ClientRectangle);

        using var line = new Pen(Color.FromArgb(120, 181, 216, 202), 1.6f);
        var margin = 14;
        var pitch = new Rectangle(margin, margin, Width - margin * 2, Height - margin * 2);
        g.DrawRectangle(line, pitch);
        g.DrawLine(line, Width / 2, pitch.Top, Width / 2, pitch.Bottom);
        var circle = Math.Min(pitch.Height - 20, 96);
        g.DrawEllipse(line, Width / 2 - circle / 2, Height / 2 - circle / 2, circle, circle);
        g.DrawRectangle(line, pitch.Left, Height / 2 - 46, 46, 92);
        g.DrawRectangle(line, pitch.Right - 46, Height / 2 - 46, 46, 92);

        if (Animate)
        {
            pulse = (pulse + 0.02f) % 1f;
            using var glow = new SolidBrush(Color.FromArgb((int)(26 + 22 * Math.Sin(pulse * Math.PI * 2)), 39, 197, 255));
            g.FillEllipse(glow, Width / 2 - 60, Height / 2 - 60, 120, 120);
        }

        TextRenderer.DrawText(g, "Play together. Stay local.", displayFont,
            new Rectangle(26, 24, Width - 52, 40), Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g,
            "One authorized host runs the game. One guest joins with a private PIN on the same LAN.",
            bodyFont, new Rectangle(26, 66, Math.Max(200, Width - 300), 40),
            ColorTranslator.FromHtml("#B5D8CA"),
            TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, "OFFLINE • NO ACCOUNT • NO RELAY", tagFont,
            new Rectangle(26, Height - 36, Width - 52, 22), ColorTranslator.FromHtml("#B5D8CA"),
            TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}
