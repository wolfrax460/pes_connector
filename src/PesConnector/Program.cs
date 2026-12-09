using System.Text;
using PesConnector.Platform;
using PesConnector.Ui;

namespace PesConnector;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (Cli.Headless.IsRequested(args))
        {
            Cli.ConsoleSession.Attach();
            return Cli.Headless.Run(args);
        }

        ApplicationConfiguration.Initialize();

        if (args.Contains("--self-check", StringComparer.Ordinal))
            return SelfCheck();

        var services = new AppServices(AppPaths.SettingsFile);
        using var form = new MainForm(services);
        var smoke = args.Contains("--ui-smoke", StringComparer.Ordinal);
        var shotIndex = Array.FindIndex(args, value => string.Equals(value, "--shot", StringComparison.Ordinal));
        var shotPath = shotIndex >= 0 && shotIndex + 1 < args.Length ? args[shotIndex + 1] : null;
        var shotDirIndex = Array.FindIndex(args, value => string.Equals(value, "--shot-dir", StringComparison.Ordinal));
        var shotDir = shotDirIndex >= 0 && shotDirIndex + 1 < args.Length ? args[shotDirIndex + 1] : null;
        var sizeIndex = Array.FindIndex(args, value => string.Equals(value, "--size", StringComparison.Ordinal));
        if (sizeIndex >= 0 && sizeIndex + 1 < args.Length && TryParseSize(args[sizeIndex + 1], out var size))
            form.ClientSize = size;

        if (args.Contains("--layout-report", StringComparer.Ordinal))
        {
            form.Show();
            Application.DoEvents();
            foreach (var key in form.PageKeys)
            {
                form.Navigate(key);
                Application.DoEvents();
            }

            Console.Write(form.LayoutReport());
            form.Close();
            return 0;
        }

        if (smoke)
            return RunSmoke(form, shotPath, shotDir);

        Application.Run(form);
        return 0;
    }

    private static int RunSmoke(MainForm form, string? shotPath, string? shotDir)
    {
        var failure = 0;
        form.Show();
        Application.DoEvents();
        using var timer = new System.Windows.Forms.Timer { Interval = 1400 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                if (shotPath is not null) SaveScreenshot(form, shotPath);
                if (shotDir is not null)
                {
                    Directory.CreateDirectory(shotDir);
                    foreach (var key in form.PageKeys)
                    {
                        form.Navigate(key);
                        Application.DoEvents();
                        Thread.Sleep(180);
                        Application.DoEvents();
                        SaveScreenshot(form, Path.Combine(shotDir, key + ".png"));
                    }


                    form.Navigate("home");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                           or System.Runtime.InteropServices.ExternalException)
            {
                Console.Error.WriteLine("Screenshot failed: " + ex.Message);
                failure = 1;
            }

            form.Close();
        };
        timer.Start();
        Application.Run(form);
        return failure;
    }

    private static bool TryParseSize(string text, out Size size)
    {
        size = Size.Empty;
        var parts = text.Split('x', 'X');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var width) || !int.TryParse(parts[1], out var height))
            return false;
        if (width < 800 || height < 520) return false;
        size = new Size(width, height);
        return true;
    }

    private static void SaveScreenshot(Form form, string path)
    {
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        Console.WriteLine($"UI smoke screenshot: {path}");
    }

    private static int SelfCheck()
    {
        var builder = new StringBuilder();
        builder.AppendLine($"PES Connector {typeof(Program).Assembly.GetName().Version}");
        builder.AppendLine($"OS: {PlatformProbe.WindowsVersion()}");
        builder.AppendLine($"Runtime: {Environment.Version}");
        builder.AppendLine($"Settings: {AppPaths.SettingsFile}");

        var adapters = Networking.LanAddressing.Adapters();
        builder.AppendLine($"Adapters: {adapters.Count}");
        foreach (var adapter in adapters)
            builder.AppendLine($"  {adapter.Address}/{adapter.PrefixLength} {adapter.Name} if={adapter.InterfaceIndex}");

        var services = new AppServices(AppPaths.SettingsFile);
        builder.AppendLine($"Selected adapter: {services.SelectedAdapter()?.Address.ToString() ?? "none"}");
        builder.AppendLine($"Settings load warning: {services.Settings.LoadWarning ?? "none"}");

        var game = services.Game;
        builder.AppendLine($"Game: {game.FileName} exists={game.Exists} version={game.FileVersion ?? "unknown"}");
        foreach (var item in Prerequisites.Check(services.Settings.GamePath, isHost: true))
            builder.AppendLine($"Prereq: {item.Name} = {item.State}");

        builder.AppendLine($"Physical pad slots: {string.Join(",", XInputReader.ConnectedSlots())}");
        services.Dispose();

        var text = builder.ToString();
        Console.Write(text);
        var path = Path.Combine(AppPaths.DataFolder, "self-check.txt");
        Directory.CreateDirectory(AppPaths.DataFolder);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return 0;
    }
}
