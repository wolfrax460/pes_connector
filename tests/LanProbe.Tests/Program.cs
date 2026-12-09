using System.Net;
using System.Net.Sockets;
using PesConnector;

static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static async Task<T> ExpectAsync<T>(Task action) where T : Exception
{
    try
    {
        await action;
        throw new Exception($"Expected {typeof(T).Name}");
    }
    catch (T ex)
    {
        return ex;
    }
}

foreach (var value in new[] { "127.0.0.1", "10.0.0.1", "172.16.0.1", "172.31.0.1", "192.168.1.1", "169.254.1.1" })
{
    Assert(LanProbe.IsLocal(IPAddress.Parse(value)), "Expected local: " + value);
    Assert(LanProbe.TryParseAddress(value, out _), "Expected dotted decimal: " + value);
}
foreach (var value in new[] { "203.0.113.1", "172.15.0.1", "172.32.0.1", "0.0.0.0", "::1",
             "::ffff:127.0.0.1", "169.254.0.1", "169.254.255.1" })
    Assert(!LanProbe.IsLocal(IPAddress.Parse(value)), "Expected rejection: " + value);
foreach (var value in new[] { "localhost", "127.1", "2130706433", "0x7F.0.0.1", "127.000.0.1" })
    Assert(!LanProbe.TryParseAddress(value, out _), "Expected a literal four-octet address: " + value);

var link = IPAddress.Parse("192.168.77.2");
Assert(LanProbe.IsSameLink(link, IPAddress.Parse("192.168.77.3"), 24), "Expected a same-subnet peer");
Assert(!LanProbe.IsSameLink(link, IPAddress.Parse("192.168.78.3"), 24), "Off-link peer must not use a gateway");
Assert(!LanProbe.IsSameLink(link, IPAddress.Parse("192.168.77.0"), 24), "Reject a subnet address");
Assert(!LanProbe.IsSameLink(link, IPAddress.Parse("192.168.77.255"), 24), "Reject subnet broadcast");
Assert(LanProbe.IsSameLink(link, IPAddress.Parse("192.168.77.3"), 31), "Support a point-to-point /31");
Assert(!LanProbe.IsSameLink(link, IPAddress.Loopback, 1), "Separate loopback and LAN");
Assert(!LanProbe.IsSameLink(link, link, 0), "Reject a default route as an adapter prefix");
Console.WriteLine("PASS: IPv4 classification, literal address parsing, and same-link checks.");

using (var host = new LanProbe(IPAddress.Loopback))
{
    var latency = await LanProbe.CheckAsync(IPAddress.Loopback);
    Assert(latency >= 0, "Invalid timing");

    using var rawClient = new TcpClient();
    using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    await rawClient.ConnectAsync(IPAddress.Loopback, LanProbe.Port, watchdog.Token);
    using var stream = rawClient.GetStream();
    await stream.WriteAsync("PESC1NOPE"u8.ToArray(), watchdog.Token);
    Assert(await stream.ReadAsync(new byte[1], watchdog.Token) == 0, "Invalid diagnostic request must close without a reply");
    Assert(await LanProbe.CheckAsync(IPAddress.Loopback, watchdog.Token) >= 0, "Listener did not accept the next check");
}
Console.WriteLine("PASS: Loopback handshake and invalid request handling.");

var disposableHost = new LanProbe(IPAddress.Loopback);
disposableHost.Dispose();
await Task.Delay(100);
disposableHost.Dispose();
using (var restartedHost = new LanProbe(IPAddress.Loopback))
    Assert(await LanProbe.CheckAsync(IPAddress.Loopback) >= 0, "Probe did not restart");
Console.WriteLine("PASS: Repeated stop and same-port restart.");

var silentListener = new TcpListener(IPAddress.Loopback, LanProbe.Port);
silentListener.Start();
try
{
    var check = LanProbe.CheckAsync(IPAddress.Loopback);
    using var accepted = await silentListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
    var timedOut = await ExpectAsync<TimeoutException>(check.WaitAsync(TimeSpan.FromSeconds(5)));
    Assert(timedOut.InnerException is OperationCanceledException, "Expected the probe deadline to time out first");

    using var cancellation = new CancellationTokenSource();
    var canceledCheck = LanProbe.CheckAsync(IPAddress.Loopback, cancellation.Token);
    using var canceledClient = await silentListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
    cancellation.Cancel();
    await ExpectAsync<OperationCanceledException>(canceledCheck.WaitAsync(TimeSpan.FromSeconds(2)));

    var unexpectedCheck = LanProbe.CheckAsync(IPAddress.Loopback);
    using var incorrectClient = await silentListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
    using var stream = incorrectClient.GetStream();
    using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    await stream.ReadExactlyAsync(new byte[9], watchdog.Token);
    await stream.WriteAsync("PESC1NOPE"u8.ToArray(), watchdog.Token);
    await ExpectAsync<IOException>(unexpectedCheck.WaitAsync(watchdog.Token));
}
finally
{
    silentListener.Stop();
}
Console.WriteLine("PASS: Loopback response deadline, caller cancellation, and invalid reply handling.");
