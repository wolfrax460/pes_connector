using System.Diagnostics;
using System.Globalization;
using System.Net;
using PesConnector.Input;
using PesConnector.Networking;
using PesConnector.Session;

namespace PesConnector.Cli;

/// <summary>
/// Console host and guest modes. They use the same room code as the UI, so a pairing
/// result here is a result for the real input channel. They carry no video, and they do
/// not deliver guest input to the game until a signed pad backend exists.
/// </summary>
internal static class Headless
{
    private const int ExitOk = 0;
    private const int ExitFailed = 1;
    private const int ExitUsage = 2;
    private static readonly string[] ModeFlags =
        ["--host", "--guest", "--headless-host", "--headless-guest", "--help", "-h"];

    /// <summary>The mode is the first argument. Later arguments are options, and --host is
    /// also a guest option, so scanning the whole line would confuse the two modes.</summary>
    public static bool IsRequested(string[] args) =>
        args.Length > 0 && ModeFlags.Contains(args[0], StringComparer.OrdinalIgnoreCase);

    public static int Run(string[] args) => RunAsync(args).GetAwaiter().GetResult();

    private static async Task<int> RunAsync(string[] args)
    {
        try
        {
            var mode = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
            switch (mode)
            {
                case "--help":
                case "-h":
                    Usage(Console.Out);
                    return ExitOk;
                case "--host":
                case "--headless-host":
                    return await RunHostAsync(args);
                case "--guest":
                case "--headless-guest":
                    return await RunGuestAsync(args);
                default:
                    throw new UsageException("The first argument must be --host or --guest.");
            }
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine("Usage error: " + ex.Message);
            Usage(Console.Error);
            return ExitUsage;
        }
    }

    private static async Task<int> RunHostAsync(string[] args)
    {
        var adapter = ResolveAdapter(Value(args, "--adapter"));
        var port = ParsePort(Value(args, "--port")) ?? RoomHost.DefaultPort;
        var roomName = Value(args, "--room") ?? "Headless room";
        var hostName = Value(args, "--name") ?? Environment.MachineName;
        var pin = Value(args, "--pin");
        var seconds = ParseSeconds(args);
        var discovery = !Flag(args, "--no-discovery") && !IPAddress.IsLoopback(adapter.Address);

        using var stop = new CancellationTokenSource();
        var cancel = new ConsoleCancelEventHandler((_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        });
        Console.CancelKeyPress += cancel;

        var started = DateTimeOffset.UtcNow;
        var pairedOnce = false;
        try
        {
            await using var host = new RoomHost(new RoomHostOptions(roomName, hostName, adapter, port, pin));
            using var advertiser = discovery ? new RoomDiscoveryHost(adapter, host.Announcement) : null;

            Log($"ROOM id={host.RoomId} pin={host.Pin} fingerprint={host.Fingerprint}");
            Log($"LISTEN address={adapter.Address}:{port} adapter=\"{adapter.Name}\" discovery={(discovery ? "on" : "off")}");
            Log("Read the PIN and the address to the other player. Press Ctrl+C to stop.");

            EventHandler onChanged = (_, _) =>
            {
                if (host.State == RoomState.Connected) pairedOnce = true;
                Log($"EVENT state={host.State} status=\"{host.Status}\" guest={host.GuestName ?? "-"}");
            };
            host.Changed += onChanged;

            var lastGate = new object();
            var last = GamepadState.Neutral;
            host.InputReceived += state =>
            {
                lock (lastGate) last = state;
            };

            while (!stop.IsCancellationRequested)
            {
                if (!await WaitAsync(TimeSpan.FromSeconds(1), stop.Token)) break;

                string described;
                lock (lastGate) described = last.Describe();
                Log($"STATUS state={host.State} guest={host.GuestName ?? "-"} frames={host.FramesReceived} " +
                    $"dropped={host.FramesDropped} last=\"{described}\"");
                if (seconds > 0 && Elapsed(started) >= seconds) break;
            }

            host.Changed -= onChanged;
            var timing = host.FrameTiming;
            var timingText = timing.IsMeasured
                ? $"arrivalMedianMs={timing.MedianMs:F1} arrivalP95Ms={timing.P95Ms:F1} arrivalMaxMs={timing.MaxMs:F1}"
                : "arrival=not-measured";
            Log($"SUMMARY state={host.State} frames={host.FramesReceived} dropped={host.FramesDropped} " +
                $"{timingText} paired={pairedOnce} seconds={Elapsed(started)}");
            return pairedOnce && host.FramesReceived > 0 ? ExitOk : ExitFailed;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    private static async Task<int> RunGuestAsync(string[] args)
    {
        var hostText = Value(args, "--host") ?? throw new UsageException("--host <ip> is required for guest mode.");
        var defaultPort = ParsePort(Value(args, "--port")) ?? RoomHost.DefaultPort;
        var (address, port) = ParseEndpoint(hostText, defaultPort);
        var pin = Value(args, "--pin") ?? throw new UsageException("--pin <six digits> is required for guest mode.");
        var guestName = Value(args, "--name") ?? Environment.MachineName;
        var roomId = Value(args, "--room") ?? SessionProtocol.WildcardRoomId;
        var fingerprint = Value(args, "--fingerprint");
        var seconds = ParseSeconds(args);

        using var stop = new CancellationTokenSource();
        var cancel = new ConsoleCancelEventHandler((_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        });
        Console.CancelKeyPress += cancel;

        try
        {
            var endpoint = new IPEndPoint(address, port);
            Log($"CONNECT host={address}:{port} room={roomId} name=\"{guestName}\"");
            RoomGuest guest;
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                guest = await RoomGuest.ConnectAsync(endpoint, roomId, guestName, pin, fingerprint, deadline.Token);
            }
            catch (Exception ex) when (ex is not UsageException)
            {
                Console.Error.WriteLine("PAIR failed: " + ex.Message);
                return ExitFailed;
            }

            await using (guest)
            {
                Log($"PAIRED host={address}:{port} slot={guest.InputSlot} fingerprint={guest.HostFingerprint} " +
                    $"pinned={guest.FingerprintPinned}");
                Log("Sending a synthetic pad pattern at about 35 frames per second.");

                var lost = 0;
                guest.Disconnected += (_, _) => Interlocked.Exchange(ref lost, 1);

                var clock = Stopwatch.StartNew();
                var nextReport = 1000L;
                while (!stop.IsCancellationRequested)
                {
                    guest.Submit(Pattern(clock.ElapsedMilliseconds));
                    if (!await WaitAsync(TimeSpan.FromMilliseconds(16), stop.Token)) break;

                    if (Volatile.Read(ref lost) != 0)
                    {
                        Log("DISCONNECTED the host closed the session.");
                        break;
                    }

                    if (clock.ElapsedMilliseconds < nextReport) continue;
                    nextReport += 1000;
                    Log($"STATUS frames={guest.FramesSent} dropped={guest.FramesDropped} " +
                        $"rtt={guest.RoundTripMs?.ToString("F1", CultureInfo.InvariantCulture) ?? "-"} ms " +
                        $"connected={guest.IsConnected}");
                    if (seconds > 0 && clock.ElapsedMilliseconds >= seconds * 1000L) break;
                }

                Log($"SUMMARY paired=true framesSent={guest.FramesSent} dropped={guest.FramesDropped} " +
                    $"rttMs={guest.RoundTripMs?.ToString("F1", CultureInfo.InvariantCulture) ?? "-"} " +
                    $"seconds={(int)clock.Elapsed.TotalSeconds} connected={guest.IsConnected}");
                return guest.FramesSent > 0 ? ExitOk : ExitFailed;
            }
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    /// <summary>A visible, repeatable pad pattern: a tap, a direction, and a moving stick.</summary>
    private static GamepadState Pattern(long elapsedMs)
    {
        var cycle = elapsedMs % 2000;
        var state = GamepadState.Neutral
            .With(PadButton.A, cycle < 250)
            .With(PadButton.DpadUp, cycle is > 1000 and < 1250);
        var x = (short)(Math.Sin(elapsedMs / 700.0) * 20000);
        return state with { LeftX = x, LeftY = (short)-x };
    }

    private static LanAdapter ResolveAdapter(string? text)
    {
        if (text is null)
        {
            return LanAddressing.Adapters().FirstOrDefault()
                ?? throw new UsageException("No local adapter has a private IPv4 address. Use --adapter <ip>.");
        }

        if (!LanAddressing.TryParseAddress(text, out var address) || address is null)
            throw new UsageException($"'{text}' is not a private IPv4 address.");

        if (IPAddress.IsLoopback(address))
            return new LanAdapter(address, 8, 1, "Loopback", "Loopback (same-PC test)");

        return LanAddressing.Find(address)
            ?? throw new UsageException($"{address} is not a local adapter. Run --self-check to list adapters.");
    }

    private static (IPAddress Address, int Port) ParseEndpoint(string text, int defaultPort)
    {
        var host = text.Trim();
        var port = defaultPort;
        var separator = host.LastIndexOf(':');
        if (separator > 0 && int.TryParse(host[(separator + 1)..], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var explicitPort))
        {
            port = ValidatePort(explicitPort);
            host = host[..separator];
        }

        if (!LanAddressing.TryParseAddress(host, out var address) || address is null)
            throw new UsageException($"'{host}' is not a private IPv4 address. Use four numbers, for example 192.168.50.2.");
        return (address, port);
    }

    private static int? ParsePort(string? text)
    {
        if (text is null) return null;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port))
            throw new UsageException("--port takes a whole number.");
        return ValidatePort(port);
    }

    private static int ValidatePort(int port) => port is >= 1024 and <= 65535
        ? port
        : throw new UsageException("A port is from 1024 to 65535.");

    private static int ParseSeconds(string[] args)
    {
        var text = Value(args, "--seconds");
        if (text is null) return 0;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < 0 or > 86_400)
            throw new UsageException("--seconds takes a whole number from 0 to 86400. Zero means run until Ctrl+C.");
        return seconds;
    }

    private static string? Value(string[] args, string name)
    {
        var index = Array.FindIndex(args, arg => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return null;
        if (index + 1 >= args.Length)
            throw new UsageException($"{name} needs a value.");
        return args[index + 1];
    }

    private static bool Flag(string[] args, string name) =>
        args.Any(arg => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));

    private static async Task<bool> WaitAsync(TimeSpan delay, CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static long Elapsed(DateTimeOffset started) =>
        (long)(DateTimeOffset.UtcNow - started).TotalSeconds;

    private static void Log(string message) =>
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} {message}");

    private static void Usage(TextWriter writer)
    {
        writer.WriteLine("PES Connector headless pairing test");
        writer.WriteLine();
        writer.WriteLine("  PesConnector.exe --host [--adapter <ip>] [--port <n>] [--room <name>]");
        writer.WriteLine("                   [--name <pc name>] [--pin <six digits>] [--no-discovery]");
        writer.WriteLine("                   [--seconds <n>]");
        writer.WriteLine();
        writer.WriteLine("  PesConnector.exe --guest --host <ip[:port]> --pin <six digits>");
        writer.WriteLine("                   [--room <id>] [--name <pc name>] [--fingerprint <16 hex>]");
        writer.WriteLine("                   [--seconds <n>]");
        writer.WriteLine();
        writer.WriteLine("The host prints its room id, PIN, fingerprint and address. Give the PIN and");
        writer.WriteLine("address to the other player. The guest sends a synthetic pad pattern, so the");
        writer.WriteLine("host counters show whether input crosses the network.");
        writer.WriteLine();
        writer.WriteLine("Both modes need no window. They carry no video and do not write input into");
        writer.WriteLine("the game. Exit codes: 0 paired and input seen, 1 no pair or no input, 2 bad usage.");
    }

    private sealed class UsageException(string message) : Exception(message);
}
