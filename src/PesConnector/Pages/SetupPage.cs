using PesConnector.Games;
using PesConnector.Platform;
using PesConnector.Settings;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class SetupPage : PageBase
{
    private readonly Label fileValue = Value("No game selected");
    private readonly Label metaValue = Value("—");
    private readonly Label compatibilityValue = Value("UNKNOWN");
    private readonly FlowLayoutPanel prerequisites = new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        BackColor = Color.Transparent,
    };
    private readonly ComboBox profile = new DarkComboBox
    {
        Width = 420,
        AccessibleName = "Video profile",
    };
    private readonly Label profileNote = Theme.MutedLabel("—");

    public SetupPage(AppServices services)
        : base(services, "Game setup",
            "Point at your own authorized installation. Nothing is patched, copied or uploaded.")
    {
        var browse = Primary("Select executable");
        browse.Click += (_, _) => SelectGame();
        var inspect = Ghost("Re-inspect");
        inspect.Click += (_, _) => RefreshPage();

        var game = new Card("Authorized game executable");
        game.Controls.Add(Row.Of(browse, inspect));
        game.Controls.Add(KeyLabel("Selected"));
        game.Controls.Add(fileValue);
        game.Controls.Add(KeyLabel("Local metadata (read only)"));
        game.Controls.Add(metaValue);
        game.Controls.Add(KeyLabel("Compatibility"));
        game.Controls.Add(compatibilityValue);
        game.Controls.Add(Theme.MutedLabel(
            "The target patch, its release and the data pack are not verified. Do not start a session for a copy you do not own."));

        var check = new Card("Prerequisites on this PC", "Detection only. This app installs nothing and changes no Windows setting.");
        check.Controls.Add(prerequisites);

        profile.Items.AddRange(VideoProfileCatalog.All
            .Select(info => (object)$"{info.Label} — {info.Width}×{info.Height} {info.Fps} FPS · {info.TargetKbps / 1000.0:0.#} Mbps")
            .ToArray());
        profile.SelectedIndex = Array.FindIndex(VideoProfileCatalog.All, info => info.Profile == services.Settings.Profile);
        if (profile.SelectedIndex < 0) profile.SelectedIndex = 0;
        profile.SelectedIndexChanged += (_, _) =>
        {
            Services.Settings.Profile = VideoProfileCatalog.All[profile.SelectedIndex].Profile;
            Services.Settings.FpsTarget = VideoProfileCatalog.All[profile.SelectedIndex].Fps;
            Services.SaveSettings();
            UpdateProfileNote();
        };

        var video = new Card("Streaming profile", "Targets for the separate Sunshine and Moonlight install. Not measured values.");
        video.Controls.Add(profile);
        video.Controls.Add(profileNote);
        video.Controls.Add(Theme.MutedLabel(
            "Start with Economy at 480p30. Move up only when the same match stays smooth on both PCs."));

        Stack.Controls.AddRange([game, check, video]);
        UpdateProfileNote();
        services.Changed += (_, _) =>
        {
            if (Visible) RefreshPage();
        };
    }

    private void SelectGame()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Select your authorized PES 2017 executable",
            Filter = "PES 2017 executables|PES2017.exe;FC 2026.exe;PES2017_FC26.exe|Executables (*.exe)|*.exe",
            CheckFileExists = true,
            RestoreDirectory = true,
            AddToRecent = false,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var probe = GameCatalog.Inspect(dialog.FileName);
        if (!probe.Exists)
        {
            Note("The selected file could not be read.", Theme.Warning);
            return;
        }

        Services.SetGamePath(probe.Path!);
        RefreshPage();
        Note(probe.Detail);
    }

    private void UpdateProfileNote()
    {
        var info = VideoProfileCatalog.Get(Services.Settings.Profile);
        profileNote.Text =
            $"{info.Width}×{info.Height} at {info.Fps} FPS, {info.TargetKbps} kbps target. "
            + $"About {VideoProfileCatalog.GigabytesPerHour(info.Profile):0.00} GB per hour of local video payload. {info.Notes}";
    }

    protected override void RefreshPage()
    {
        var game = Services.Game;
        fileValue.Text = game.Path ?? "No game selected";
        fileValue.ForeColor = game.Exists ? Theme.Text : Theme.Muted;
        metaValue.Text = game.Exists
            ? $"{game.FileName} · {game.SizeBytes / 1024.0 / 1024.0:0.0} MB · version {game.FileVersion ?? "unknown"} · product {game.ProductName ?? "unknown"}"
            : "—";
        compatibilityValue.Text = game.Exists ? game.Compatibility : "UNKNOWN";
        compatibilityValue.ForeColor = game.Exists ? Theme.Warning : Theme.Muted;

        prerequisites.Controls.Clear();
        var list = Prerequisites.Check(Services.Settings.GamePath, Services.Host is not null);
        foreach (var item in list)
        {
            var row = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 2, 0, 6),
                BackColor = Color.Transparent,
            };
            var state = Theme.TextLabel($"{item.Name} — {item.State}", item.Ok ? Theme.Success : Theme.Warning);
            var detail = Theme.MutedLabel(item.Detail);
            detail.MaximumSize = new Size(820, 0);
            row.Controls.Add(state);
            row.Controls.Add(detail);
            prerequisites.Controls.Add(row);
        }
    }
}
