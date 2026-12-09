using PesConnector.Platform;
using PesConnector.Ui;

namespace PesConnector.Pages;

internal sealed class AboutPage : PageBase
{
    private readonly Label runtimeValue = Value("—");

    public AboutPage(AppServices services)
        : base(services, "About",
            "An independent companion. Not affiliated with Konami or EA.")
    {
        var product = new Card("PES Connector");
        product.Controls.Add(Value($"Version {services.Version} — Phase 1 input room and diagnostics"));
        product.Controls.Add(Theme.MutedLabel(
            "This build lets two Windows PCs find each other on a local network, pair with a PIN, "
            + "and carry a private controller input channel. Video and audio still come from a separate, "
            + "approved Sunshine and Moonlight install."));
        product.Controls.Add(KeyLabel("Runtime"));
        product.Controls.Add(runtimeValue);
        product.Controls.Add(Theme.MutedLabel(
            "The application is self-contained when published, needs no account, and makes no network "
            + "connection other than the local discovery and room ports."));

        var limits = new Card("Known limits and open gates");
        limits.Controls.Add(Theme.MutedLabel(
            "• Two players have not completed a real match over an isolated LAN with this build.\n"
            + "• No approved signed virtual pad backend is wired to the guest input channel.\n"
            + "• No gameplay latency, frame pacing, encode or decode measurement exists yet.\n"
            + "• WAN absence is a manual check, not an application guarantee.\n"
            + "• The target patch release and data pack remain unverified."));

        var notices = new Card("Licenses and notices");
        notices.Controls.Add(Theme.MutedLabel(
            "PES Connector source: MIT. See LICENSE in the repository.\n"
            + "Sunshine: GPL-3.0, installed separately from the official release.\n"
            + "Moonlight: GPL-3.0, installed separately from the official release.\n"
            + "ViGEmBus: BSD-3-Clause driver, archived upstream. Detected only; this build does not install or drive it.\n"
            + "No game files, game assets, drivers or third-party binaries are included."));

        var safety = new Card("Safety");
        safety.Controls.Add(Theme.MutedLabel(
            "This app does not patch the game, bypass licensing or driver signing, disable Windows security, "
            + "forward ports, or upload research. It writes only a local settings file and optional local reports."));

        Stack.Controls.AddRange([product, limits, notices, safety]);
        runtimeValue.Text = $"{PlatformProbe.WindowsVersion()} · .NET {Environment.Version} · {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}";
    }
}
