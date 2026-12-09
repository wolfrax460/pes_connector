using System.Net;
using PesConnector;
static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
foreach (var value in new[] { "127.0.0.1", "10.0.0.1", "172.16.0.1", "172.31.0.1", "192.168.1.1", "169.254.1.1" })
    Assert(LanProbe.IsLocal(IPAddress.Parse(value)), "Expected local: " + value);
foreach (var value in new[] { "8.8.8.8", "172.15.0.1", "172.32.0.1", "0.0.0.0", "::1" })
    Assert(!LanProbe.IsLocal(IPAddress.Parse(value)), "Expected rejection: " + value);
using (var host = new LanProbe(IPAddress.Loopback))
{
    var latency = await LanProbe.CheckAsync(IPAddress.Loopback);
    Assert(latency >= 0, "Invalid timing");
}
Console.WriteLine("PASS: IPv4 classification and loopback request/reply.");
