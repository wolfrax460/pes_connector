using PesConnector.Input;
using PesConnector.Platform;
using PesConnector.Settings;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class ControllersPage : PageBase
{
    private static readonly string[] KeyChoices =
    [
        "Up", "Down", "Left", "Right", "Space", "Enter", "Tab", "LeftShift", "RightShift",
        "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
        "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
        "D1", "D2", "D3", "D4", "D5",
    ];

    private readonly Dictionary<string, ComboBox> bindings = new(StringComparer.Ordinal);
    private readonly Label padValue = new()
    {
        AutoSize = true,
        Font = Theme.Mono,
        ForeColor = Theme.Text,
        Margin = new Padding(0, 2, 0, 6),
        Text = "No physical controller detected",
    };
    private readonly Label mapValue = new()
    {
        AutoSize = true,
        Font = Theme.Mono,
        ForeColor = Theme.Cyan,
        Margin = new Padding(0, 2, 0, 6),
        Text = "—",
    };
    private readonly TrackBar deadzone = new()
    {
        Minimum = 0,
        Maximum = 35,
        TickFrequency = 5,
        Width = 260,
        BackColor = Theme.Surface,
        AccessibleName = "Deadzone percent",
    };
    private readonly Label deadzoneValue = Theme.MutedLabel("12 %");
    private readonly CheckBox testKeys = new()
    {
        Text = "Capture bound keys on this PC for a live test",
        AccessibleName = "Capture bound keys for a live test",
        AutoSize = true,
        ForeColor = Theme.Text,
        BackColor = Color.Transparent,
    };
    private readonly System.Windows.Forms.Timer live = new() { Interval = 80 };

    public ControllersPage(AppServices services)
        : base(services, "Controllers",
            "Physical pads first. The guest keyboard maps to a separate virtual player when an approved backend exists.")
    {
        var physical = new Card("This PC — physical controller", "Read only XInput check. Windows slot numbers are not game sides.");
        physical.Controls.Add(padValue);
        physical.Controls.Add(Theme.MutedLabel(
            "Assign sides inside the game after the pads are connected. The host keeps its own controller."));

        var mapping = new Card("Guest keyboard map", "Keys are read only while capture is on, and only for these actions.");
        var grid = new TableLayoutPanel
        {
            ColumnCount = 4,
            RowCount = 0,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 4, 0, 6),
        };
        // Auto-sized columns follow the font at 125 % and 150 % DPI. Fixed pixel columns
        // clipped the action names at a high scale.
        for (var column = 0; column < 4; column++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var actions = GuestControlMap.Actions;
        for (var index = 0; index < actions.Length; index += 2)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowCount = grid.RowStyles.Count;
            AddBinding(grid, actions[index], 0, grid.RowCount - 1);
            if (index + 1 < actions.Length) AddBinding(grid, actions[index + 1], 2, grid.RowCount - 1);
        }

        mapping.Controls.Add(grid);
        mapping.Controls.Add(KeyLabel("Left stick deadzone"));
        deadzone.Value = services.Settings.Controls.DeadzonePercent;
        deadzone.Scroll += (_, _) =>
        {
            deadzoneValue.Text = $"{deadzone.Value} %";
        };
        mapping.Controls.Add(Row.Of(deadzone, deadzoneValue));

        var save = Primary("Save mapping");
        save.Click += (_, _) => SaveMapping();
        var reset = Ghost("Reset to defaults");
        reset.Click += (_, _) =>
        {
            foreach (var (action, combo) in bindings)
                combo.Text = GuestControlMap.DefaultBindings()[action];
            deadzone.Value = 12;
            Note("Defaults restored. Select Save mapping to keep them.", Theme.Warning);
        };
        mapping.Controls.Add(Row.Of(save, reset));

        var test = new Card("Live mapped state", "This preview never leaves this PC unless a room is paired and capture is on.");
        test.Controls.Add(mapValue);
        test.Controls.Add(testKeys);
        test.Controls.Add(Theme.MutedLabel(
            "The hook is removed when the room is left, the app closes, or this box is cleared. It never swallows keys."));

        Stack.Controls.AddRange([physical, mapping, test]);
        live.Tick += (_, _) => UpdateLive();
        live.Start();
        testKeys.CheckedChanged += (_, _) => ToggleTestCapture();
        services.Changed += (_, _) =>
        {
            if (Visible) UpdateLive();
        };
        deadzoneValue.Text = $"{deadzone.Value} %";
    }

    private void AddBinding(TableLayoutPanel grid, string action, int column, int row)
    {
        var label = Theme.TextLabel(action);
        label.Margin = new Padding(0, 10, 8, 0);
        var combo = new DarkComboBox(editable: true)
        {
            Width = 210,
            Margin = new Padding(0, 6, 24, 2),
            AccessibleName = action + " key",
        };
        combo.Items.AddRange(KeyChoices);
        combo.Text = Services.Settings.Controls.Bindings.GetValueOrDefault(action, string.Empty);
        bindings[action] = combo;
        grid.Controls.Add(label, column, row);
        grid.Controls.Add(combo, column + 1, row);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        live.Enabled = Visible;
        if (!Visible && testKeys.Checked) testKeys.Checked = false;
    }

    private void SaveMapping()
    {
        var map = Services.Settings.Controls;
        foreach (var (action, combo) in bindings)
        {
            var key = combo.Text.Trim();
            if (GuestControlMap.IsValidKeyName(key)) map.Bindings[action] = key;
        }

        map.DeadzonePercent = deadzone.Value;
        map.Normalize();
        Services.SaveSettings();
        foreach (var (action, combo) in bindings)
            combo.Text = map.Bindings.GetValueOrDefault(action, string.Empty);
        Note("Mapping saved locally.");
    }

    private void ToggleTestCapture()
    {
        try
        {
            if (testKeys.Checked)
            {
                Services.EnableKeyboardCapture();
                Note("Test capture on. Bound keys only.");
            }
            else
            {
                Services.DisableKeyboardCapture();
                Note("Test capture off.");
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            testKeys.Checked = false;
            Note($"Key capture is unavailable. {ex.Message}", Theme.Danger);
        }
    }

    private void UpdateLive()
    {
        padValue.Text = Services.LocalPadSlot >= 0
            ? $"Slot {Services.LocalPadSlot}: {Services.LocalPad.Describe()}"
            : "No physical controller detected";
        padValue.ForeColor = Services.LocalPadSlot >= 0 ? Theme.Text : Theme.Muted;

        var keys = Services.Keys;
        if (keys is null)
        {
            mapValue.Text = "Capture is off";
            return;
        }

        var state = Services.Settings.Controls.Evaluate(new HashSet<string>(keys.Snapshot(), StringComparer.Ordinal));
        mapValue.Text = state.Describe();
    }
}
