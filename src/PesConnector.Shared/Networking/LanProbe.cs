using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PesConnector.Networking;

/// <summary>
/// Unauthenticated local diagnostic probe. It answers a fixed request with a fixed reply
/// so two Windows PCs can confirm a direct LAN path. It is not a game room, not
/// authenticated, and its round trip is not gameplay latency.
/// </summary>
public sealed class LanProbe : IDisposable
{
    public const int Port = 42717;
    private const int MaxConcurrentClients = 4;
    private static readonly byte[] Request = "PESC1PING"u8.ToArray();
    private static readonly byte[] Reply = "PESC1PONG"u8.ToArray();
    private static readonly TimeSpan ClientDeadline = TimeSpan.FromSeconds(2);

    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim slots = new(MaxConcurrentClients, MaxConcurrentClients);
    private readonly List<Task> clients = [];
    private readonly Lock clientsGate = new();
    private readonly Task loop;
    private int disposed;

    public static bool IsLocal(IPAddress ip) => LanAddressing.IsLocal(ip);

    public static bool TryParseAddress(string? text, out IPAddress? address) =>
        LanAddressing.TryParseAddress(text, out address);

    public static bool IsSameLink(IPAddress source, IPAddress target, int prefixLength) =>
        LanAddressing.IsSameLink(source, target, prefixLength);

    public static IPAddress[] Addresses() => LanAddressing.Adapters().Select(adapter => adapter.Address).ToArray();

    public bool IsRunning => !loop.IsCompleted;
    public Task Completion => loop;

    public LanProbe(IPAddress address)
    {
        if (!LanAddressing.IsLocal(address))
            throw new ArgumentException("Select a local IPv4 address.", nameof(address));

        LanAdapter? scope = null;
        if (!IPAddress.IsLoopback(address))
        {
            scope = LanAddressing.Find(address)
                ?? throw new InvalidOperationException(
                    "The selected LAN address is ambiguous or no longer available.");
        }

        listener = new TcpListener(address, Port);
        try
        {
            listener.ExclusiveAddressUse = true;
            if (scope is not null) ScopeSocket(listener.Server, scope);
            listener.Start(8);
            loop = ServeAsync(scope, stop.Token);
        }
        catch
        {
            listener.Stop();
            slots.Dispose();
            stop.Dispose();
            throw;
        }
    }

    private async Task ServeAsync(LanAdapter? scope, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (SocketException)
                {
                    break;
                }

                Track(HandleClientAsync(client, scope, token));
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    private void Track(Task task)
    {
        lock (clientsGate) clients.Add(task);
        _ = task.ContinueWith(done =>
        {
            lock (clientsGate) clients.Remove(done);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private async Task HandleClientAsync(TcpClient client, LanAdapter? scope, CancellationToken token)
    {
        var acquired = false;
        try
        {
            // A slow or silent peer must not stall the accept loop. Excess peers are dropped.
            acquired = await slots.WaitAsync(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
            if (!acquired) return;

            using (client)
            {
                if (client.Client.RemoteEndPoint is not IPEndPoint peer) return;
                var allowed = scope is null ? IPAddress.IsLoopback(peer.Address) : scope.CanReach(peer.Address);
                if (!allowed) return;
                if (scope is not null) ScopeSocket(client.Client, scope);

                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(ClientDeadline);
                await using var stream = client.GetStream();
                var buffer = new byte[Request.Length];
                await stream.ReadExactlyAsync(buffer, deadline.Token).ConfigureAwait(false);
                if (!buffer.AsSpan().SequenceEqual(Request)) return;
                if (scope is not null && !scope.CanReach(peer.Address)) return;
                await stream.WriteAsync(Reply, deadline.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (acquired) slots.Release();
        }
    }

    /// <summary>Sends one probe request and returns the measured round trip. Not gameplay latency.</summary>
    public static async Task<double> CheckAsync(IPAddress address, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!LanAddressing.IsLocal(address))
            throw new ArgumentException("Use a private, link-local or loopback IPv4 address.", nameof(address));

        LanAdapter? scope = null;
        if (!IPAddress.IsLoopback(address))
        {
            var routes = LanAddressing.Adapters().Where(adapter => adapter.CanReach(address))
                .DistinctBy(adapter => adapter.InterfaceIndex).Take(2).ToArray();
            scope = routes.Length switch
            {
                1 => routes[0],
                0 => throw new InvalidOperationException(
                    "No direct route to that host was found. Check that both PCs share the same LAN."),
                _ => throw new InvalidOperationException(
                    "More than one adapter has a direct route to that address. Use an unambiguous test LAN.")
            };
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        using var client = new TcpClient(AddressFamily.InterNetwork);
        if (scope is not null)
        {
            ScopeSocket(client.Client, scope);
            client.Client.Bind(new IPEndPoint(scope.Address, 0));
        }

        try
        {
            await client.ConnectAsync(address, Port, deadline.Token).ConfigureAwait(false);
            if (scope is not null && !scope.CanReach(address))
                throw new InvalidOperationException("The direct route changed during the connection.");
            await using var stream = client.GetStream();
            var watch = Stopwatch.StartNew();
            await stream.WriteAsync(Request, deadline.Token).ConfigureAwait(false);
            var buffer = new byte[Reply.Length];
            await stream.ReadExactlyAsync(buffer, deadline.Token).ConfigureAwait(false);
            if (!buffer.AsSpan().SequenceEqual(Reply)) throw new IOException("Unexpected probe reply.");
            return watch.Elapsed.TotalMilliseconds;
        }
        catch (OperationCanceledException ex) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new TimeoutException(
                "Probe timed out. Check that the host listener is running and reachable.", ex);
        }
    }

    internal static void ScopeSocket(Socket socket, LanAdapter adapter)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("LAN diagnostics require Windows.");
        // Winsock's IP_UNICAST_IF selects the outgoing IPv4 interface by index.
        const SocketOptionName unicastInterface = (SocketOptionName)31;
        var index = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(index, adapter.InterfaceIndex);
        socket.SetSocketOption(SocketOptionLevel.IP, unicastInterface, index);
        socket.Ttl = 1;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try
        {
            stop.Cancel();
            try
            {
                loop.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) { }

            Task[] pending;
            lock (clientsGate) pending = clients.ToArray();
            if (pending.Length > 0)
            {
                try
                {
                    Task.WaitAll(pending, TimeSpan.FromSeconds(5));
                }
                catch (AggregateException) { }
            }
        }
        finally
        {
            slots.Dispose();
            stop.Dispose();
        }
    }
}
