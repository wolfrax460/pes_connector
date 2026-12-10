using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using PesConnector.Input;
using PesConnector.Networking;
using PesConnector.Session;
using PesConnector.Settings;

// Regression suite for the offline companion. All checks run on loopback or in memory,
// so they are safe in CI. A live discovery check is opt-in and never required.

var passed = 0;
var failures = new List<string>();

void Check(string name, Action test)
{
    try
    {
        test();
        passed++;
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception ex)
    {
        failures.Add($"{name}: {ex.Message}");
        Console.WriteLine($"FAIL  {name}: {ex.Message}");
    }
}

async Task CheckAsync(string name, Func<Task> test)
{
    try
    {
        await test();
        passed++;
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception ex)
    {
        failures.Add($"{name}: {ex.Message}");
        Console.WriteLine($"FAIL  {name}: {ex.Message}");
    }
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static void Equal<T>(T expected, T actual, string what)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"{what}: expected {expected}, got {actual}");
}

static async Task<T> ExpectAsync<T>(Func<Task> action, string what) where T : Exception
{
    try
    {
        await action();
    }
    catch (T ex)
    {
        return ex;
    }
    catch (Exception ex)
    {
        throw new Exception($"{what}: expected {typeof(T).Name}, got {ex.GetType().Name}: {ex.Message}");
    }

    throw new Exception($"{what}: expected {typeof(T).Name}, no exception was thrown");
}

static async Task WaitUntilAsync(Func<bool> condition, string what, int milliseconds = 4000)
{
    var deadline = Environment.TickCount64 + milliseconds;
    while (Environment.TickCount64 < deadline)
    {
        if (condition()) return;
        await Task.Delay(25);
    }

    throw new Exception($"{what}: timed out");
}

static int FreePort()
{
    using var probe = new TcpListener(IPAddress.Loopback, 0);
    probe.Start();
    var port = ((IPEndPoint)probe.LocalEndpoint).Port;
    probe.Stop();
    return port;
}

// ---------------------------------------------------------------- addressing

Check("IPv4 classification accepts private, link-local and loopback literals", () =>
{
    foreach (var value in new[] { "127.0.0.1", "10.0.0.1", "172.16.0.1", "172.31.0.1", "192.168.1.1", "169.254.1.1" })
    {
        Assert(LanAddressing.IsLocal(IPAddress.Parse(value)), "Expected local: " + value);
        Assert(LanAddressing.TryParseAddress(value, out _), "Expected dotted decimal: " + value);
    }
});

Check("IPv4 classification rejects public, reserved and non-literal input", () =>
{
    foreach (var value in new[] { "203.0.113.1", "172.15.0.1", "172.32.0.1", "0.0.0.0", "::1",
                 "::ffff:127.0.0.1", "169.254.0.1", "169.254.255.1" })
        Assert(!LanAddressing.IsLocal(IPAddress.Parse(value)), "Expected rejection: " + value);
    foreach (var value in new[] { "localhost", "127.1", "2130706433", "0x7F.0.0.1", "127.000.0.1", "", "  " })
        Assert(!LanAddressing.TryParseAddress(value, out _), "Expected a literal four-octet address: " + value);
});

Check("Same-link checks reject gateways, network and broadcast values", () =>
{
    var link = IPAddress.Parse("192.168.77.2");
    Assert(LanAddressing.IsSameLink(link, IPAddress.Parse("192.168.77.3"), 24), "Expected a same-subnet peer");
    Assert(!LanAddressing.IsSameLink(link, IPAddress.Parse("192.168.78.3"), 24), "Off-link peer must not use a gateway");
    Assert(!LanAddressing.IsSameLink(link, IPAddress.Parse("192.168.77.0"), 24), "Reject a subnet address");
    Assert(!LanAddressing.IsSameLink(link, IPAddress.Parse("192.168.77.255"), 24), "Reject subnet broadcast");
    Assert(LanAddressing.IsSameLink(link, IPAddress.Parse("192.168.77.3"), 31), "Support a point-to-point /31");
    Assert(!LanAddressing.IsSameLink(link, IPAddress.Loopback, 1), "Separate loopback and LAN");
    Assert(!LanAddressing.IsSameLink(link, link, 0), "Reject a default route as an adapter prefix");
    Assert(!LanAddressing.IsSameLink(link, IPAddress.Parse("192.168.77.2"), 32), "Reject a /32 as a link");
});

// ---------------------------------------------------------------- probe

await CheckAsync("Probe handshake, invalid request and restart", async () =>
{
    using (var host = new LanProbe(IPAddress.Loopback))
    {
        Assert(await LanProbe.CheckAsync(IPAddress.Loopback) >= 0, "Invalid timing");

        using var rawClient = new TcpClient();
        using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await rawClient.ConnectAsync(IPAddress.Loopback, LanProbe.Port, watchdog.Token);
        await using var stream = rawClient.GetStream();
        await stream.WriteAsync("PESC1NOPE"u8.ToArray(), watchdog.Token);
        Assert(await stream.ReadAsync(new byte[1], watchdog.Token) == 0,
            "Invalid diagnostic request must close without a reply");
        Assert(await LanProbe.CheckAsync(IPAddress.Loopback, watchdog.Token) >= 0,
            "Listener did not accept the next check");
    }

    var disposableHost = new LanProbe(IPAddress.Loopback);
    disposableHost.Dispose();
    await Task.Delay(100);
    disposableHost.Dispose();
    using var restarted = new LanProbe(IPAddress.Loopback);
    Assert(await LanProbe.CheckAsync(IPAddress.Loopback) >= 0, "Probe did not restart");
});

await CheckAsync("A silent peer cannot stall the probe listener", async () =>
{
    using var host = new LanProbe(IPAddress.Loopback);
    using var silent = new TcpClient();
    using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(6));
    await silent.ConnectAsync(IPAddress.Loopback, LanProbe.Port, watchdog.Token);
    await Task.Delay(50);

    var started = Environment.TickCount64;
    Assert(await LanProbe.CheckAsync(IPAddress.Loopback, watchdog.Token) >= 0, "Probe failed while a silent peer waited");
    Assert(Environment.TickCount64 - started < 2500, "Probe waited behind the silent peer");
});

await CheckAsync("Probe timeout, cancellation and invalid reply", async () =>
{
    var silentListener = new TcpListener(IPAddress.Loopback, LanProbe.Port);
    silentListener.Start();
    try
    {
        var check = LanProbe.CheckAsync(IPAddress.Loopback);
        using var accepted = await silentListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await ExpectAsync<TimeoutException>(async () => await check.WaitAsync(TimeSpan.FromSeconds(6)),
            "Deadline");

        using var cancellation = new CancellationTokenSource();
        var canceledCheck = LanProbe.CheckAsync(IPAddress.Loopback, cancellation.Token);
        using var canceledClient = await silentListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        await ExpectAsync<OperationCanceledException>(
            async () => await canceledCheck.WaitAsync(TimeSpan.FromSeconds(2)), "Caller cancellation");

        var unexpectedCheck = LanProbe.CheckAsync(IPAddress.Loopback);
        using var incorrectClient = await silentListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        using var stream = incorrectClient.GetStream();
        using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await stream.ReadExactlyAsync(new byte[9], watchdog.Token);
        await stream.WriteAsync("PESC1NOPE"u8.ToArray(), watchdog.Token);
        await ExpectAsync<IOException>(async () => await unexpectedCheck.WaitAsync(watchdog.Token), "Invalid reply");
    }
    finally
    {
        silentListener.Stop();
    }
});

// ---------------------------------------------------------------- discovery

Check("Discovery messages round trip and sanitize names", () =>
{
    var room = new RoomAnnouncement("A1B2C3D4", "Kitchen | Cup\n", "Host PC", "0123456789ABCDEF",
        IPAddress.Parse("192.168.1.20"), RoomHost.DefaultPort, 0, 2, DateTimeOffset.UtcNow);
    var bytes = DiscoveryProtocol.Build(room);
    Assert(bytes.Length <= DiscoveryProtocol.MaxMessageBytes, "Message exceeded the limit");
    Assert(DiscoveryProtocol.TryParse(bytes, IPAddress.Parse("192.168.1.20"), DateTimeOffset.UtcNow,
        out var parsed) && parsed is not null, "Valid message was rejected");
    Equal("Kitchen  Cup", parsed!.RoomName, "Sanitized room name");
    Equal("A1B2C3D4", parsed.RoomId, "Room id");
    Equal(2, parsed.MaxPlayers, "Max players");
});

Check("Discovery rejects bad versions, fields, names and non-local sources", () =>
{
    var valid = DiscoveryProtocol.Build(new RoomAnnouncement("A1B2C3D4", "Room", "Host", "0123456789ABCDEF",
        IPAddress.Parse("10.1.2.3"), 42718, 0, 2, DateTimeOffset.UtcNow));
    Assert(!DiscoveryProtocol.TryParse(valid, IPAddress.Parse("203.0.113.9"), DateTimeOffset.UtcNow, out _),
        "A public source must be rejected");

    string[] bad =
    [
        "PESC1DISC|2|A1B2C3D4|42718|0|2|0123456789ABCDEF|Host|Room\n",
        "PESC1DISC|1|XYZ|42718|0|2|0123456789ABCDEF|Host|Room\n",
        "PESC1DISC|1|A1B2C3D4|99|0|2|0123456789ABCDEF|Host|Room\n",
        "PESC1DISC|1|A1B2C3D4|42718|3|2|0123456789ABCDEF|Host|Room\n",
        "PESC1DISC|1|A1B2C3D4|42718|0|2|short|Host|Room\n",
        "PESC1DISC|1|A1B2C3D4|42718|0|2|0123456789ABCDEF|Host\n",
        "PESC1DISC|1|A1B2C3D4|42718|0|2|0123456789ABCDEF|Ho|st|Room\n",
        "PESC2DISC|1|A1B2C3D4|42718|0|2|0123456789ABCDEF|Host|Room\n",
    ];
    foreach (var line in bad)
        Assert(!DiscoveryProtocol.TryParse(Encoding.UTF8.GetBytes(line), IPAddress.Parse("10.1.2.3"),
            DateTimeOffset.UtcNow, out _), "Expected rejection: " + line.Trim());

    var oversized = new byte[DiscoveryProtocol.MaxMessageBytes + 1];
    Assert(!DiscoveryProtocol.TryParse(oversized, IPAddress.Parse("10.1.2.3"), DateTimeOffset.UtcNow, out _),
        "Oversized message must be rejected");
});

Check("Room directory deduplicates and expires announcements", () =>
{
    var directory = new RoomDirectory(TimeSpan.FromSeconds(6));
    var now = DateTimeOffset.UtcNow;
    var room = new RoomAnnouncement("A1B2C3D4", "Room", "Host", "0123456789ABCDEF",
        IPAddress.Parse("10.1.2.3"), 42718, 0, 1, now);
    directory.Update(room, now);
    directory.Update(room with { RoomName = "Renamed" }, now.AddSeconds(2));
    Equal(1, directory.Count, "Deduplicated count");
    Equal("Renamed", directory.Snapshot(now.AddSeconds(3))[0].RoomName, "Latest announcement wins");
    Equal(0, directory.Snapshot(now.AddSeconds(20)).Count, "Expired room must disappear");
});

if (Environment.GetEnvironmentVariable("PESC_LIVE_DISCOVERY") == "1")
{
    await CheckAsync("Live discovery broadcast on a real adapter", async () =>
    {
        var adapter = LanAddressing.Adapters().FirstOrDefault()
            ?? throw new Exception("No eligible adapter");
        var announcement = new RoomAnnouncement("A1B2C3D4", "Live test", "Host", "0123456789ABCDEF",
            adapter.Address, 42718, 0, 1, DateTimeOffset.UtcNow);
        using var browser = new RoomDiscoveryBrowser(TimeSpan.FromSeconds(10));
        using var advertiser = new RoomDiscoveryHost(adapter, () => announcement, TimeSpan.FromMilliseconds(300));
        await WaitUntilAsync(() => browser.Rooms().Count > 0, "Live discovery", 8000);
        Equal("A1B2C3D4", browser.Rooms()[0].RoomId, "Discovered room");
    });
}
else
{
    Console.WriteLine("SKIP  Live discovery broadcast (set PESC_LIVE_DISCOVERY=1 to include it)");
}

// ---------------------------------------------------------------- protocol

Check("Session frames round trip and reject malformed input", () =>
{
    var frame = SessionProtocol.Encode(SessionMessageType.Input, 7, new byte[] { 1, 2, 3 });
    Equal(SessionProtocol.Version, frame[0], "Version byte");
    Equal((byte)SessionMessageType.Input, frame[1], "Type byte");
    Equal((ushort)3, System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(2, 2)), "Length");

    var badVersion = (byte[])frame.Clone();
    badVersion[0] = 9;
    var badType = (byte[])frame.Clone();
    badType[1] = 200;
    var oversized = new byte[SessionProtocol.HeaderSize];
    oversized[0] = SessionProtocol.Version;
    oversized[1] = (byte)SessionMessageType.Input;
    System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(oversized.AsSpan(2, 2), 600);

    static SessionProtocolException ReadFault(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        try
        {
            SessionProtocol.ReadAsync(stream, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (SessionProtocolException ex)
        {
            return ex;
        }

        throw new Exception("Expected a protocol error");
    }

    ReadFault(badVersion);
    ReadFault(badType);
    ReadFault(oversized);
    ReadFault(frame[..4]);
});

Check("Hello, challenge, ready and refusal messages validate strictly", () =>
{
    var hello = SessionMessages.Hello("A1B2C3D4", "Guest");
    Assert(SessionMessages.TryReadHello(hello, out var roomId, out var name), "Hello rejected");
    Equal("A1B2C3D4", roomId, "Hello room id");
    Equal("Guest", name, "Hello name");
    Assert(!SessionMessages.TryReadHello(hello[..^1], out _, out _), "Truncated hello must fail");
    Assert(!SessionMessages.TryReadHello(SessionMessages.Hello("ZZZZZZZZ", "Guest"), out _, out _),
        "Non-hex room id must fail");

    var longName = new string('x', 40);
    Assert(SessionMessages.TryReadHello(SessionMessages.Hello("A1B2C3D4", longName), out _, out var trimmed),
        "Long name must be bounded");
    Assert(trimmed.Length <= SessionProtocol.MaxNameBytes, "Long name was not bounded");

    var nonce = new byte[32];
    Random.Shared.NextBytes(nonce);
    var challenge = SessionMessages.Challenge(nonce, 50_000);
    Assert(SessionMessages.TryReadChallenge(challenge, out var readNonce, out var iterations), "Challenge rejected");
    Equal(50_000, iterations, "Iterations");
    Assert(readNonce.SequenceEqual(nonce), "Nonce changed");

    var refusal = SessionMessages.Refused(RefusalReason.BadProof, "Wrong room PIN.");
    Assert(SessionMessages.TryReadRefusal(refusal, out var reason, out var message), "Refusal rejected");
    Equal(RefusalReason.BadProof, reason, "Refusal reason");
    Equal("Wrong room PIN.", message, "Refusal message");
    Assert(!SessionMessages.TryReadHello(SessionMessages.Hello("A1B2C3D4", "Guest")[..8], out _, out _),
        "Short hello must fail");
});

Check("PIN proof is deterministic and PIN specific", () =>
{
    var nonce = new byte[32];
    Random.Shared.NextBytes(nonce);
    var a = SessionMessages.ComputeProof("123456", nonce, SessionProtocol.MinProofIterations);
    var b = SessionMessages.ComputeProof("123456", nonce, SessionProtocol.MinProofIterations);
    var c = SessionMessages.ComputeProof("123457", nonce, SessionProtocol.MinProofIterations);
    Assert(a.SequenceEqual(b), "Same PIN and nonce must match");
    Assert(!a.SequenceEqual(c), "Different PIN must differ");
    Equal(SessionProtocol.ProofBytes, a.Length, "Proof length");

    var threw = false;
    try
    {
        SessionMessages.ComputeProof("", nonce, SessionProtocol.MinProofIterations);
    }
    catch (ArgumentException)
    {
        threw = true;
    }

    Assert(threw, "Empty PIN must be rejected");
});

// ---------------------------------------------------------------- input

Check("Gamepad state survives the wire and clamps hostile values", () =>
{
    var state = new GamepadState((ushort)(PadButton.A | PadButton.DpadUp | PadButton.RightShoulder), 12, 250,
        -30000, 32000, 0, -1);
    var bytes = state.ToBytes();
    Equal(GamepadState.WireSize, bytes.Length, "Wire size");
    Assert(GamepadState.TryRead(bytes, out var parsed), "State rejected");
    Equal(state, parsed, "Round trip");

    var hostile = new GamepadState(0xFFFF, 0, 0, short.MinValue, short.MaxValue, 0, 0);
    var sanitized = hostile.Sanitized();
    Equal((ushort)0x3FFF, sanitized.Buttons, "Unknown buttons cleared");
    Equal((short)-32767, sanitized.LeftX, "MinValue clamped");
    Assert(!GamepadState.TryRead(bytes[..11], out _), "Short input must fail");
    Assert(!GamepadState.TryRead(new byte[20], out _), "Long input must fail");
});

Check("Guest keyboard map resolves keys, deadzone and duplicate prevention", () =>
{
    var map = new GuestControlMap();
    map.Normalize();
    var state = map.Evaluate(new HashSet<string>(["Up", "Z", "X"], StringComparer.Ordinal));
    Assert(state.Has(PadButton.A), "Pass key must press A");
    Assert(state.Has(PadButton.B), "Shoot key must press B");
    Equal((short)-32767, state.LeftY, "Up must give a full negative Y");

    var insideDeadzone = map.Evaluate(new HashSet<string>(StringComparer.Ordinal), (100, 100));
    Equal((short)0, insideDeadzone.LeftX, "Deadzone must zero the axis");
    Equal((short)0, insideDeadzone.LeftY, "Deadzone must zero the axis");

    map.Bindings["Pass"] = "Z";
    map.Bindings["Shoot"] = "Z";
    map.Bindings["Through"] = "not a control key";
    map.Normalize();
    Equal(1, map.Bindings.Values.Count(value => value == "Z"), "Duplicate keys must be removed");
    Equal(GuestControlMap.DefaultBindings()["Through"], map.Bindings["Through"], "Invalid key must fall back");

    map.DeadzonePercent = 400;
    map.Normalize();
    Equal(40, map.DeadzonePercent, "Deadzone must be clamped");
});

// ---------------------------------------------------------------- settings

Check("Settings survive a save and load, and clamp bad values", () =>
{
    var folder = Path.Combine(Path.GetTempPath(), "pesc-tests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(folder);
    var path = Path.Combine(folder, "settings.json");
    try
    {
        var settings = new AppSettings
        {
            RoomName = "  Test Cup  ",
            GuestName = "Player 2",
            FpsTarget = 60,
            Profile = VideoProfile.High,
            Controls = new GuestControlMap { DeadzonePercent = 99 },
        };
        settings.Controls.Bindings["Pass"] = "Enter";
        settings.Save(path);
        var loaded = AppSettings.Load(path);
        Equal("Test Cup", loaded.RoomName, "Room name trimmed");
        Equal("Player 2", loaded.GuestName, "Guest name");
        Equal(60, loaded.FpsTarget, "Frame rate");
        Equal(VideoProfile.High, loaded.Profile, "Profile");
        Equal(40, loaded.Controls.DeadzonePercent, "Deadzone clamp on load");
        Assert(loaded.Controls.Bindings.ContainsKey("Pass"), "Mapping persisted");

        File.WriteAllText(path, "{ not valid json");
        var recovered = AppSettings.Load(path);
        Equal("Local Room", recovered.RoomName, "Corrupt file must fall back");
        Assert(recovered.LoadWarning is not null, "Corrupt file must report a warning");

        var hostile = AppSettings.Load(Path.Combine(folder, "missing.json"));
        Equal(30, hostile.FpsTarget, "Missing file defaults");
        Assert(hostile.LoadWarning is null, "Missing file is not a warning");
    }
    finally
    {
        Directory.Delete(folder, recursive: true);
    }
});

Check("Video profiles describe bounded targets", () =>
{
    var economy = VideoProfileCatalog.Get(VideoProfile.Economy);
    Equal(854, economy.Width, "Economy width");
    Equal(30, economy.Fps, "Economy frame rate");
    Assert(VideoProfileCatalog.GigabytesPerHour(VideoProfile.Economy) is > 0.5 and < 1.0, "Payload estimate");
    Assert(VideoProfileCatalog.All.Length == Enum.GetValues<VideoProfile>().Length, "Every profile is described");
});

Check("Frame timing reports median, p95 and max from a controlled clock", () =>
{
    var now = 0L;
    var stats = new FrameTimingStats(() => now);
    Assert(!stats.Snapshot().IsMeasured, "An empty window must read as not measured");

    // 20 frames at 16 ms, then one stall of 200 ms, then 9 more at 16 ms.
    var step = Stopwatch.Frequency * 16 / 1000;
    stats.Record();
    for (var i = 0; i < 20; i++) { now += step; stats.Record(); }
    now += Stopwatch.Frequency * 200 / 1000; stats.Record();
    for (var i = 0; i < 9; i++) { now += step; stats.Record(); }

    var snap = stats.Snapshot();
    Equal(31L, snap.Frames, "Frames counted");
    Equal(30, snap.Samples, "Intervals counted");
    Assert(snap.IsMeasured, "Thirty samples are enough to report");
    Assert(Math.Abs(snap.MedianMs - 16) < 0.5, $"Median {snap.MedianMs}");
    Assert(Math.Abs(snap.MaxMs - 200) < 0.5, $"Max {snap.MaxMs}");
    Assert(snap.P95Ms >= 16 && snap.P95Ms <= 200, $"p95 {snap.P95Ms}");

    stats.Reset();
    var cleared = stats.Snapshot();
    Equal(0L, cleared.Frames, "Reset clears frames");
    Assert(!cleared.IsMeasured, "Reset reads as not measured");
});

Check("Frame timing ring stays bounded and ignores a backwards clock", () =>
{
    var now = 1_000_000L;
    var stats = new FrameTimingStats(() => now);
    stats.Record();
    for (var i = 0; i < FrameTimingStats.Capacity * 3; i++) { now += Stopwatch.Frequency / 100; stats.Record(); }
    Equal(FrameTimingStats.Capacity, stats.Snapshot().Samples, "Window is capped");
    now -= Stopwatch.Frequency; // clock jumps back
    stats.Record();
    Assert(stats.Snapshot().MaxMs < 1000, "A backwards jump must not create a huge interval");
});

Check("Endpoint parser accepts IP with or without a port and rejects bad input", () =>
{
    Assert(LanAddressing.TryParseEndpoint("10.5.112.254", 42718, out var a, out var p) && p == 42718 && a!.ToString() == "10.5.112.254", "Bare IP");
    Assert(LanAddressing.TryParseEndpoint(" 10.5.112.254:42718 ", 1, out _, out p) && p == 42718, "IP with port");
    Assert(LanAddressing.TryParseEndpoint("192.168.1.10:5000", 42718, out _, out p) && p == 5000, "Custom port");
    foreach (var bad in new[] { "10.5.112.254:", "10.5.112.254:0", "10.5.112.254:65536", "10.5.112.254:12ab",
                 "10.5.112.254:1:2", "8.8.8.8:42718", "example.com:42718", "::1", "", "  " })
        Assert(!LanAddressing.TryParseEndpoint(bad, 42718, out _, out _), "Expected rejection: " + bad);
    Assert(!LanAddressing.TryParseEndpoint(null, 42718, out _, out _), "Null");
});

Check("PIN normalizer accepts pasted forms and rejects wrong lengths", () =>
{
    foreach (var good in new[] { "016544", "016 544", " 016-544 ", "016\u00A0544" })
        Assert(RoomPin.TryNormalize(good, out var pin) && pin == "016544", "Expected 016544 from: " + good);
    foreach (var bad in new[] { "0165444", "01654", "01654a", "", "      ", "١٢٣٤٥٦" })
        Assert(!RoomPin.TryNormalize(bad, out _), "Expected rejection: " + bad);
    Assert(!RoomPin.TryNormalize(null, out _), "Null");
});

Check("Match guide never reports unobserved steps as done", () =>
{
    var none = new MatchFacts(false, false, false, false, false, null);
    var host = MatchGuide.ForHost(none);
    Assert(host.All(step => step.State != GuideState.Done), "Nothing observed means nothing is done");
    Assert(host.Any(step => step.Title.Contains("gamepad") && step.State == GuideState.Blocked), "Pad step is blocked, not ready");

    var ready = MatchGuide.ForHost(new MatchFacts(true, true, true, false, true, "192.168.137.1"));
    Equal(GuideState.Done, ready[0].State, "Room open is done");
    Equal(GuideState.Done, ready[1].State, "Paired is done");
    Equal(GuideState.Manual, ready[2].State, "Sunshine setup stays manual, the app cannot see it");
    Equal(GuideState.Blocked, ready[3].State, "A detected pad service is still not wired by this app");
    Assert(!ready.Any(step => step.State == GuideState.Done && step.Title.Contains("Start")), "Game start is never done");

    var guest = MatchGuide.ForGuest(new MatchFacts(false, true, false, true, false, "192.168.137.1"));
    Equal(GuideState.Done, guest[0].State, "Guest paired is done");
    Equal(GuideState.Done, guest[1].State, "Moonlight found is done");
    Assert(guest[2].Detail.Contains("192.168.137.1"), "Moonlight step names the host IP");
    Assert(guest[2].Detail.Contains("different PIN"), "Warns that the room PIN and Moonlight PIN differ");
    Assert(guest.All(step => step.StateLabel.Length > 0), "Every step has a text label");
});

// ---------------------------------------------------------------- session

LanAdapter loopbackAdapter(int port) => new(IPAddress.Loopback, 8, 1, "Loopback", "Loopback test adapter");

await CheckAsync("Room host and guest pair over TLS with the PIN", async () =>
{
    var port = FreePort();
    await using var host = new RoomHost(new RoomHostOptions("Test Room", "Host PC", loopbackAdapter(port), port,
        "123456"));
    Equal("123456", host.Pin, "A fixed PIN is kept");
    var received = new List<GamepadState>();
    host.InputReceived += state =>
    {
        lock (received) received.Add(state);
    };

    var guest = await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId,
        "Guest PC", "123456", host.Fingerprint);
    try
    {
        Equal((ushort)1, guest.InputSlot, "Guest input slot");
        Assert(guest.FingerprintPinned, "Discovery fingerprint must be pinned");
        Equal(host.Fingerprint, guest.HostFingerprint, "Fingerprint match");
        Assert(host.State == RoomState.Connected, "Host must report a connected guest");

        guest.Submit(new GamepadState((ushort)PadButton.X, 0, 0, 3210, -3210, 0, 0));
        await WaitUntilAsync(() => host.FramesReceived > 0, "Host received input");
        await WaitUntilAsync(() =>
        {
            lock (received) return received.Any(state => state.Has(PadButton.X));
        }, "Host raised the guest state");

        await WaitUntilAsync(() => guest.RoundTripMs is not null, "Guest measured a control round trip", 6000);
    }
    finally
    {
        await guest.DisposeAsync();
    }

    await WaitUntilAsync(() => host.State == RoomState.Listening, "Host returned to listening");
    Assert(host.GuestName is null, "Guest name must clear");
    lock (received)
        Assert(received.Last() == GamepadState.Neutral, "A neutral frame must follow a disconnect");
});

await CheckAsync("Wrong PIN is refused and repeated failures block the peer", async () =>
{
    var port = FreePort();
    await using var host = new RoomHost(new RoomHostOptions("Test Room", "Host PC", loopbackAdapter(port), port));
    var wrongPin = host.Pin == "000000" ? "111111" : "000000";
    for (var attempt = 0; attempt < 3; attempt++)
    {
        var failure = await ExpectAsync<InvalidOperationException>(async () =>
                await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId, "Guest",
                    wrongPin, null),
            "Wrong PIN");
        Assert(failure.Message.Length > 0, "Refusal must carry a reason");
    }

    // After three failures the host drops the peer before any pairing message.
    await ExpectAsync<Exception>(async () =>
            await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId, "Guest",
                host.Pin, null),
        "Blocked peer");
});

await CheckAsync("A second guest is refused while one is paired, and manual join works", async () =>
{
    var port = FreePort();
    await using var host = new RoomHost(new RoomHostOptions("Test Room", "Host PC", loopbackAdapter(port), port));
    var first = await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId, "Guest 1",
        host.Pin, null);
    try
    {
        Assert(!first.FingerprintPinned, "Manual join has no discovered fingerprint");
        var busy = await ExpectAsync<InvalidOperationException>(async () =>
                await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId, "Guest 2",
                    host.Pin, null),
            "Second guest");
        // The refusal must arrive inside the secure session, not as a plain-text frame or a reset.
        Assert(busy.Message.Contains("already has a guest", StringComparison.OrdinalIgnoreCase),
            "Busy refusal must state the reason: " + busy.Message);
    }
    finally
    {
        await first.DisposeAsync();
    }

    var manual = await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port),
        SessionProtocol.WildcardRoomId, "Guest 3", host.Pin, null);
    await manual.DisposeAsync();
});

await CheckAsync("A busy host caps concurrent refusal handshakes", async () =>
{
    var port = FreePort();
    await using var host = new RoomHost(new RoomHostOptions("Test Room", "Host PC", loopbackAdapter(port), port));
    var guest = await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId, "Guest 1",
        host.Pin, null);
    var flood = new List<TcpClient>();
    try
    {
        // Twelve peers that connect while the room is busy and never start a TLS handshake.
        for (var i = 0; i < 12; i++)
        {
            var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port);
            flood.Add(client);
        }

        await WaitUntilAsync(() => host.BusyHandshakePeak == RoomHost.MaxConcurrentRefusals,
            "The refusal slots filled", 4000);
        await WaitUntilAsync(() => host.BusyHandshakesDropped > 0, "Extra peers closed at accept", 4000);

        Assert(host.BusyHandshakesInFlight <= RoomHost.MaxConcurrentRefusals,
            $"In-flight refusal handshakes {host.BusyHandshakesInFlight} exceeded the cap");
        Equal(RoomHost.MaxConcurrentRefusals, host.BusyHandshakePeak, "Refusal handshake peak");

        // The paired guest keeps its channel while the flood waits.
        guest.Submit(new GamepadState((ushort)PadButton.A, 0, 0, 0, 0, 0, 0));
        await WaitUntilAsync(() => host.FramesReceived > 0, "Guest input during the flood");
    }
    finally
    {
        foreach (var client in flood) client.Dispose();
        await guest.DisposeAsync();
    }

    await WaitUntilAsync(() => host.BusyHandshakesInFlight == 0, "Refusal handshakes ended", 15000);
});

await CheckAsync("Guest frames reach the pad backend and go neutral on leave", async () =>
{
    var port = FreePort();
    await using var host = new RoomHost(new RoomHostOptions("Test Room", "Host PC", loopbackAdapter(port), port));
    Assert(host.PadBackend is NullPadBackend, "The default backend must deliver nothing");
    Assert(!host.PadBackend.IsAvailable, "An unqualified path must not report availability");

    var backend = new RecordingPadBackend();
    host.PadBackend = backend;

    var guest = await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId, "Guest 1",
        host.Pin, null);
    guest.Submit(new GamepadState((ushort)PadButton.B, 0, 0, 1234, 0, 0, 0));
    await WaitUntilAsync(() => backend.States.Any(state => state.Has(PadButton.B)), "Backend received the pad state");
    await guest.DisposeAsync();

    await WaitUntilAsync(() =>
            backend.States.Count > 0 && backend.States[backend.States.Count - 1] == GamepadState.Neutral,
        "Backend received a neutral state after the guest left");
    Equal(0L, host.PadBackendFailures, "Backend failures");
});

await CheckAsync("A mismatched fingerprint is rejected before pairing", async () =>
{
    var port = FreePort();
    await using var host = new RoomHost(new RoomHostOptions("Test Room", "Host PC", loopbackAdapter(port), port));
    await ExpectAsync<Exception>(async () =>
            await RoomGuest.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), host.RoomId, "Guest",
                host.Pin, "0000000000000000"),
        "Fingerprint mismatch");
});

await CheckAsync("Room announcement reflects live state", async () =>
{
    var port = FreePort();
    await using var host = new RoomHost(new RoomHostOptions("Living Room Cup", "Host PC",
        loopbackAdapter(port), port));
    var announcement = host.Announcement();
    Equal(host.RoomId, announcement.RoomId, "Announcement room id");
    Equal(host.Fingerprint, announcement.Fingerprint, "Announcement fingerprint");
    Equal(0, announcement.Players, "Empty room occupancy");
    Equal(1, announcement.MaxPlayers, "Single guest room");
});

// ---------------------------------------------------------------- summary

Console.WriteLine();
Console.WriteLine($"{passed} check(s) passed, {failures.Count} failed.");
if (failures.Count > 0)
{
    foreach (var failure in failures) Console.WriteLine("  - " + failure);
    return 1;
}

return 0;

/// <summary>Test backend that records every state it receives.</summary>
sealed class RecordingPadBackend : IPadBackend
{
    private readonly List<GamepadState> states = [];

    public string Name => "Recording test backend";

    public bool IsAvailable => true;

    public IReadOnlyList<GamepadState> States
    {
        get
        {
            lock (states) return states.ToArray();
        }
    }

    public void Submit(GamepadState state)
    {
        lock (states) states.Add(state);
    }

    public void Dispose() { }
}
