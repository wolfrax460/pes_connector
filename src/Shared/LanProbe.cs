using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PesConnector;

public sealed class LanProbe : IDisposable
{
    public const int Port = 42717;
    private static readonly byte[] Request = "PESC1PING"u8.ToArray();
    private static readonly byte[] Reply = "PESC1PONG"u8.ToArray();
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;

    public static bool IsLocal(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31
            || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254
            || b[0] == 127;
    }

    public static IPAddress[] Addresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up &&
            n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Select(a => a.Address).Where(IsLocal).Distinct().ToArray();

    public LanProbe(IPAddress address)
    {
        if (!IsLocal(address)) throw new ArgumentException("Select a local IPv4 address.");
        listener = new TcpListener(address, Port);
        listener.Start(8);
        loop = ServeAsync(stop.Token);
    }

    private async Task ServeAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(token);
                if (client.Client.RemoteEndPoint is not IPEndPoint peer || !IsLocal(peer.Address))
                    continue;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                using var stream = client.GetStream();
                var buffer = new byte[Request.Length];
                await stream.ReadExactlyAsync(buffer, deadline.Token);
                if (buffer.AsSpan().SequenceEqual(Request))
                    await stream.WriteAsync(Reply, deadline.Token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (SocketException) when (token.IsCancellationRequested) { break; }
            catch (ObjectDisposedException) when (token.IsCancellationRequested) { break; }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
        }
    }

    public static async Task<double> CheckAsync(IPAddress address, CancellationToken token = default)
    {
        if (!IsLocal(address)) throw new ArgumentException("Use a private or link-local IPv4 address.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        using var client = new TcpClient(AddressFamily.InterNetwork);
        await client.ConnectAsync(address, Port, deadline.Token);
        using var stream = client.GetStream();
        var watch = Stopwatch.StartNew();
        await stream.WriteAsync(Request, deadline.Token);
        var buffer = new byte[Reply.Length];
        await stream.ReadExactlyAsync(buffer, deadline.Token);
        if (!buffer.AsSpan().SequenceEqual(Reply)) throw new IOException("Unexpected probe reply.");
        return watch.Elapsed.TotalMilliseconds;
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
        _ = loop.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
