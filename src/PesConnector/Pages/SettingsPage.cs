using System.Diagnostics;
using PesConnector.Platform;
using PesConnector.Settings;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class SettingsPage : PageBase
{
    private readonly TextBox hostName;
    private readonly TextBox guestName;
    private readonly TextBox roomName;
    private readonly ComboBox fps;
    private readonly CheckBox neutralize;
    private readonly CheckBox reducedMotion;
    private readonly Label settingsPathValue;

    public SettingsPage(AppServices services)
        : base(services, "Settings",
            "Everything stays on this PC. No telemetry, no account, no cloud.")
    {
        hostName = Input(services.Settings.HostName, 240);
        hostName.AccessibleName = "Host display name";
        guestName = Input(services.Settings.GuestName, 240);
        guestName.AccessibleName = "Guest display name";
        roomName = Input(services.Settings.RoomName, 240);
        roomName.AccessibleName = "Default room name";

        fps = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 120,
            BackColor = Theme.SurfaceDeep,
            ForeColor = Theme.Text,
            AccessibleName = "Video frame rate target",
        };
        Theme.AttachFocus(fps);
        fps.Items.AddRange(["30", "60"]);
        fps.SelectedItem = services.Settings.FpsTarget == 60 ? "60" : "30";

        neutralize = new CheckBox
        {
            Text = "Send a neutral input frame when this window loses focus",
            AccessibleName = "Send a neutral input frame when the window loses focus",
            AutoSize = true,
            Checked = services.Settings.NeutralizeOnFocusLoss,
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
        };
        reducedMotion = new CheckBox
        {
            Text = "Reduce motion (no hero animation)",
            AccessibleName = "Reduce motion, no hero animation",
            AutoSize = true,
            Checked = services.Settings.ReducedMotion,
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
        };

        var save = Primary("Save settings");
        save.Click += (_, _) => Save();
        var reset = Ghost("Reset to defaults");
        reset.Click += (_, _) => ResetDefaults();

        var identity = new Card("Identity on the local network", "Shown to a paired peer only.");
        identity.Controls.Add(KeyLabel("Host name"));
        identity.Controls.Add(hostName);
        identity.Controls.Add(KeyLabel("Guest name"));
        identity.Controls.Add(guestName);
        identity.Controls.Add(KeyLabel("Default room name"));
        identity.Controls.Add(roomName);
        identity.Controls.Add(KeyLabel("Video frame rate target"));
        identity.Controls.Add(fps);
        identity.Controls.Add(Row.Of(save, reset));

        var behaviour = new Card("Behaviour");
        behaviour.Controls.Add(neutralize);
        behaviour.Controls.Add(reducedMotion);
        behaviour.Controls.Add(Theme.MutedLabel(
            "Input is released and a neutral frame is sent when this window loses focus, so no control sticks."));

        settingsPathValue = Value(AppPaths.SettingsFile);
        settingsPathValue.Font = Theme.Mono;

        var data = new Card("Local data");
        data.Controls.Add(KeyLabel("Settings file"));
        data.Controls.Add(settingsPathValue);
        var open = Ghost("Open folder");
        open.Click += (_, _) => OpenFolder();
        var export = Ghost("Export diagnostics");
        export.Click += (_, _) => Export();
        data.Controls.Add(Row.Of(open, export));
        data.Controls.Add(Theme.MutedLabel(
            "The export masks addresses and leaves out the PIN, key captures, payloads and file paths."));

        Stack.Controls.AddRange([identity, behaviour, data]);
    }

    private void Save()
    {
        var settings = Services.Settings;
        settings.HostName = hostName.Text.Trim();
        settings.GuestName = guestName.Text.Trim();
        settings.RoomName = roomName.Text.Trim();
        settings.FpsTarget = fps.SelectedItem as string == "60" ? 60 : 30;
        settings.NeutralizeOnFocusLoss = neutralize.Checked;
        settings.ReducedMotion = reducedMotion.Checked;
        settings.Sanitize();
        Services.SaveSettings();
        hostName.Text = settings.HostName;
        guestName.Text = settings.GuestName;
        roomName.Text = settings.RoomName;
        Note("Settings saved to this PC.");
    }

    private void ResetDefaults()
    {
        var defaults = new AppSettings();
        var settings = Services.Settings;
        settings.HostName = defaults.HostName;
        settings.GuestName = defaults.GuestName;
        settings.RoomName = defaults.RoomName;
        settings.FpsTarget = defaults.FpsTarget;
        settings.NeutralizeOnFocusLoss = defaults.NeutralizeOnFocusLoss;
        settings.ReducedMotion = defaults.ReducedMotion;
        settings.Profile = defaults.Profile;
        settings.Controls = new Input.GuestControlMap();
        Services.SaveSettings();
        hostName.Text = settings.HostName;
        guestName.Text = settings.GuestName;
        roomName.Text = settings.RoomName;
        fps.SelectedItem = "30";
        neutralize.Checked = settings.NeutralizeOnFocusLoss;
        reducedMotion.Checked = settings.ReducedMotion;
        Note("Defaults restored. Game path and adapter are unchanged.", Theme.Warning);
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Services.SettingsFolder);
            Process.Start(new ProcessStartInfo
            {
                FileName = Services.SettingsFolder,
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception
                                       or UnauthorizedAccessException)
        {
            Note($"The folder did not open. {ex.Message}", Theme.Warning);
        }
    }

    private void Export()
    {
        try
        {
            var path = Diagnostics.Write(Services);
            Note($"Diagnostic report written to {Path.GetFileName(path)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Note($"The report was not written. {ex.Message}", Theme.Danger);
        }
    }
}
