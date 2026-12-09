using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PesConnector.Input;
using PesConnector.Networking;

namespace PesConnector.Session;

public enum RoomState
{
    Stopped,
    Listening,
    Connected,
}

public sealed record RoomHostOptions(string RoomName, string HostName, LanAdapter Adapter,
    int Port = RoomHost.DefaultPort, string? Pin = null);

/// <summary>
/// Host side of one private input room. The room uses TLS with an ephemeral self-signed
/// certificate pinned by the guest and a PIN proof, so a peer must know the PIN to pair.
/// It carries controller state only; it never carries video, commands or file paths.
/// </summary>
public sealed class RoomHost : IAsyncDisposable
{
    public const int DefaultPort = 42718;
    public const int ProofIterations = 60_000;
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan BlockDuration = TimeSpan.FromMinutes(10);
    private const int MaxFailures = 3;

    /// <summary>How many refused peers may hold a TLS handshake at the same time.</summary>
    public const int MaxConcurrentRefusals = 2;

    private readonly RoomHostOptions options;
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim guestSlot = new(1, 1);
    private readonly SemaphoreSlim refusalSlots = new(MaxConcurrentRefusals, MaxConcurrentRefusals);
    private readonly List<Task> guests = [];
    private readonly Lock gate = new();
    private readonly Dictionary<IPAddress, FailureRecord> failures = [];
    private readonly byte[] challengeNonce = RandomNumberGenerator.GetBytes(32);
    private readonly X509Certificate2 certificate;
    private readonly Task loop;
    private int disposed;

    private RoomState state = RoomState.Stopped;
    private string status = "Room is not open.";
    private string? guestName;
    private IPAddress? guestAddress;
    private DateTimeOffset? connectedAt;
    private long framesReceived;
    private long framesDropped;
    private readonly FrameTimingStats frameTiming = new();
    private DateTimeOffset? lastInputAt;
    private ushort lastSequence = ushort.MaxValue;
    private long rateWindowStart = Environment.TickCount64;
    private int rateWindowCount;
    private int busyHandshakesInFlight;
    private int busyHandshakePeak;
    private long busyHandshakesDropped;
    private long padBackendFailures;
    private IPadBackend padBackend = NullPadBackend.Instance;

    public string RoomId { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
    public string Pin { get; }
    public string Fingerprint { get; }
    public int Port => options.Port;

    public event EventHandler? Changed;

    /// <summary>Raised on a background thread. The handler must not block.</summary>
    public event Action<GamepadState>? InputReceived;

    /// <summary>
    /// Where the guest pad is delivered. It defaults to <see cref="NullPadBackend"/>: the room
    /// validates and counts guest input, but nothing is written to the game. The owner of the
    /// backend disposes it; the room never does.
    /// </summary>
    public IPadBackend PadBackend
    {
        get => Volatile.Read(ref padBackend);
        set => padBackend = value ?? NullPadBackend.Instance;
    }

    /// <summary>Backend calls that threw. A backend fault never stops the room.</summary>
    public long PadBackendFailures => Interlocked.Read(ref padBackendFailures);

    /// <summary>TLS handshakes now running for refused extra peers.</summary>
    public int BusyHandshakesInFlight => Volatile.Read(ref busyHandshakesInFlight);

    /// <summary>Highest number of concurrent refusal handshakes seen on this room.</summary>
    public int BusyHandshakePeak => Volatile.Read(ref busyHandshakePeak);

    /// <summary>Connections closed without a handshake because the refusal cap was full.</summary>
    public long BusyHandshakesDropped => Interlocked.Read(ref busyHandshakesDropped);

    public RoomHost(RoomHostOptions options)
    {
        this.options = options;
        Pin = ResolvePin(options.Pin);
        certificate = SessionCertificates.CreateEphemeral();
        Fingerprint = SessionCertificates.Fingerprint(certificate);
        listener = new TcpListener(options.Adapter.Address, options.Port);
        listener.ExclusiveAddressUse = true;
        try
        {
            listener.Start(8);
            state = RoomState.Listening;
            status = $"Waiting for one guest on {options.Adapter.Address}:{options.Port}.";
            loop = AcceptLoopAsync(stop.Token);
        }
        catch
        {
            certificate.Dispose();
            guestSlot.Dispose();
            stop.Dispose();
            throw;
        }
    }

    public RoomState State
    {
        get
        {
            lock (gate) return state;
        }
    }

    public string Status
    {
        get
        {
            lock (gate) return status;
        }
    }

    public string? GuestName
    {
        get
        {
            lock (gate) return guestName;
        }
    }

    public IPAddress? GuestAddress
    {
        get
        {
            lock (gate) return guestAddress;
        }
    }

    public DateTimeOffset? ConnectedAt
    {
        get
        {
            lock (gate) return connectedAt;
        }
    }

    public long FramesReceived => Interlocked.Read(ref framesReceived);

    public long FramesDropped => Interlocked.Read(ref framesDropped);

    /// <summary>Arrival-interval statistics of accepted guest frames. Not gameplay latency.</summary>
    public FrameTimingSnapshot FrameTiming => frameTiming.Snapshot();

    public DateTimeOffset? LastInputAt
    {
        get
        {
            lock (gate) return lastInputAt;
        }
    }

    public RoomAnnouncement Announcement() => new(RoomId, options.RoomName, options.HostName, Fingerprint,
        options.Adapter.Address, options.Port, State == RoomState.Connected ? 1 : 0, 1, DateTimeOffset.UtcNow);

    private void SetStatus(RoomState next, string message)
    {
        lock (gate)
        {
            state = next;
            status = message;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task AcceptLoopAsync(CancellationToken token)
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
                catch (ObjectDisposedException)
                {
                    break;
                }

                // One guest owns the slot. A peer that arrives while the room is busy still
                // gets a TLS session, so the guest can show a real refusal instead of a reset.
                // A flood of such peers must not pile up handshakes: only a fixed number run at
                // once. The rest are closed at accept, before any key exchange work starts.
                if (!await guestSlot.WaitAsync(0, CancellationToken.None).ConfigureAwait(false))
                {
                    if (refusalSlots.Wait(0))
                    {
                        Track(RefuseBusyAsync(client, token));
                    }
                    else
                    {
                        Interlocked.Increment(ref busyHandshakesDropped);
                        client.Dispose();
                    }

                    continue;
                }

                Track(HandleGuestAsync(client, token));
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    private void Track(Task task)
    {
        lock (gate) guests.Add(task);
        _ = task.ContinueWith(done =>
        {
            lock (gate) guests.Remove(done);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>Completes the secure handshake, then refuses the extra peer inside the session.</summary>
    private async Task RefuseBusyAsync(TcpClient client, CancellationToken token)
    {
        var running = Interlocked.Increment(ref busyHandshakesInFlight);
        int peak;
        do
        {
            peak = Volatile.Read(ref busyHandshakePeak);
        }
        while (running > peak && Interlocked.CompareExchange(ref busyHandshakePeak, running, peak) != peak);

        try
        {
            using (client)
            {
                try
                {
                    await RefuseInsideSessionAsync(client, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (IOException) { }
                catch (SocketException) { }
                catch (AuthenticationException) { }
                catch (ObjectDisposedException) { }
            }
        }
        finally
        {
            Interlocked.Decrement(ref busyHandshakesInFlight);
            refusalSlots.Release();
        }
    }

    private async Task RefuseInsideSessionAsync(TcpClient client, CancellationToken token)
    {
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(HandshakeTimeout);
            await using var ssl = new SslStream(client.GetStream(), false);
            await ssl.AuthenticateAsServerAsync(ServerOptions(), deadline.Token).ConfigureAwait(false);

            // Read the greeting first, so the guest has finished writing before the refusal.
            try
            {
                await SessionProtocol.ReadAsync(ssl, deadline.Token).ConfigureAwait(false);
            }
            catch (SessionProtocolException) { }

            await RefuseAsync(ssl, RefusalReason.Busy, "The host already has a guest.", deadline.Token)
                .ConfigureAwait(false);
            SetStatus(RoomState.Listening, "A second guest was refused while the room is busy.");
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (SocketException) { }
        catch (AuthenticationException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task HandleGuestAsync(TcpClient client, CancellationToken token)
    {
        var peer = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
        var clean = false;
        try
        {
            using (client)
            {
                if (peer is not null && IsBlocked(peer))
                {
                    SetStatus(RoomState.Listening, "Refused a blocked address.");
                    return;
                }

                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(HandshakeTimeout);
                await using var ssl = new SslStream(client.GetStream(), false);
                await ssl.AuthenticateAsServerAsync(ServerOptions(), deadline.Token).ConfigureAwait(false);

                var hello = await SessionProtocol.ReadAsync(ssl, deadline.Token).ConfigureAwait(false);
                if (hello.Type != SessionMessageType.Hello
                    || !SessionMessages.TryReadHello(hello.Payload, out var roomId, out var name))
                {
                    await RefuseAsync(ssl, RefusalReason.Malformed, "Unexpected greeting.", deadline.Token)
                        .ConfigureAwait(false);
                    return;
                }

                if (!string.Equals(roomId, RoomId, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(roomId, SessionProtocol.WildcardRoomId, StringComparison.Ordinal))
                {
                    await RefuseAsync(ssl, RefusalReason.RoomMismatch, "This room is closed or renamed.",
                        deadline.Token).ConfigureAwait(false);
                    SetStatus(RoomState.Listening, "Refused a guest for a different room.");
                    return;
                }

                await WriteAsync(ssl, SessionProtocol.Encode(SessionMessageType.Challenge, 0,
                    SessionMessages.Challenge(challengeNonce, ProofIterations)), deadline.Token).ConfigureAwait(false);

                var auth = await SessionProtocol.ReadAsync(ssl, deadline.Token).ConfigureAwait(false);
                var expected = SessionMessages.ComputeProof(Pin, challengeNonce, ProofIterations);
                if (auth.Type != SessionMessageType.Authenticate
                    || !CryptographicOperations.FixedTimeEquals(auth.Payload, expected))
                {
                    RecordFailure(peer);
                    await RefuseAsync(ssl, RefusalReason.BadProof, "Wrong room PIN.", deadline.Token)
                        .ConfigureAwait(false);
                    SetStatus(RoomState.Listening, "A guest used a wrong PIN.");
                    return;
                }

                if (peer is not null) ClearFailures(peer);
                await WriteAsync(ssl, SessionProtocol.Encode(SessionMessageType.Ready, 0,
                    SessionMessages.Ready(1)), deadline.Token).ConfigureAwait(false);

                lock (gate)
                {
                    guestName = name;
                    guestAddress = peer;
                    connectedAt = DateTimeOffset.UtcNow;
                    frameTiming.Reset();
                    lastInputAt = null;
                    lastSequence = ushort.MaxValue;
                    rateWindowCount = 0;
                    rateWindowStart = Environment.TickCount64;
                }

                clean = true;
                SetStatus(RoomState.Connected, $"Paired with {name}.");

                while (!token.IsCancellationRequested)
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
                    idle.CancelAfter(IdleTimeout);
                    var frame = await SessionProtocol.ReadAsync(ssl, idle.Token).ConfigureAwait(false);
                    switch (frame.Type)
                    {
                        case SessionMessageType.Input:
                            ApplyInput(frame);
                            break;
                        case SessionMessageType.KeepAlive:
                            await WriteAsync(ssl, SessionProtocol.Encode(SessionMessageType.Pong, frame.Sequence,
                                ReadOnlySpan<byte>.Empty), idle.Token).ConfigureAwait(false);
                            break;
                        case SessionMessageType.Bye:
                            SetStatus(RoomState.Listening, "The guest left.");
                            return;
                        default:
                            await RefuseAsync(ssl, RefusalReason.Malformed, "Unexpected message.", idle.Token)
                                .ConfigureAwait(false);
                            return;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            if (clean) SetStatus(RoomState.Listening, "The guest stopped responding.");
        }
        catch (SessionProtocolException ex)
        {
            SetStatus(RoomState.Listening, $"Session closed: {ex.Message}");
        }
        catch (IOException)
        {
            if (clean) SetStatus(RoomState.Listening, "The guest connection closed.");
        }
        catch (SocketException)
        {
            if (clean) SetStatus(RoomState.Listening, "The guest connection failed.");
        }
        catch (AuthenticationException)
        {
            SetStatus(RoomState.Listening, "A guest failed the secure handshake.");
        }
        finally
        {
            if (clean)
            {
                lock (gate)
                {
                    guestName = null;
                    guestAddress = null;
                    connectedAt = null;
                    lastInputAt = null;
                }

                InputReceived?.Invoke(GamepadState.Neutral);
                Deliver(GamepadState.Neutral);
                if (State != RoomState.Stopped)
                    SetStatus(RoomState.Listening, $"Waiting for one guest on {options.Adapter.Address}:{options.Port}.");
            }

            guestSlot.Release();
        }
    }

    private void ApplyInput(SessionFrame frame)
    {
        if (!GamepadState.TryRead(frame.Payload, out var state)) return;

        var windowStart = Environment.TickCount64;
        lock (gate)
        {
            if (!SessionFlow.IsNewer(frame.Sequence, lastSequence))
            {
                Interlocked.Increment(ref framesDropped);
                return;
            }

            if (windowStart - rateWindowStart >= 1000)
            {
                rateWindowStart = windowStart;
                rateWindowCount = 0;
            }

            if (++rateWindowCount > SessionProtocol.MaxInputFramesPerSecond)
            {
                Interlocked.Increment(ref framesDropped);
                return;
            }

            lastSequence = frame.Sequence;
            lastInputAt = DateTimeOffset.UtcNow;
        }

        frameTiming.Record();

        var sanitized = state.Sanitized();
        Interlocked.Increment(ref framesReceived);
        InputReceived?.Invoke(sanitized);
        Deliver(sanitized);
    }

    /// <summary>Sends one state to the pad backend. A backend fault is counted, never rethrown.</summary>
    private void Deliver(GamepadState state)
    {
        try
        {
            Volatile.Read(ref padBackend).Submit(state);
        }
        catch (Exception)
        {
            Interlocked.Increment(ref padBackendFailures);
        }
    }

    private SslServerAuthenticationOptions ServerOptions() => new()
    {
        ServerCertificate = certificate,
        ClientCertificateRequired = false,
        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
    };

    /// <summary>A fixed PIN is allowed for scripted tests; it must be exactly six digits.</summary>
    private static string ResolvePin(string? requested)
    {
        if (string.IsNullOrEmpty(requested)) return RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        if (requested.Length != 6 || !requested.All(char.IsAsciiDigit))
            throw new ArgumentException("A room PIN is exactly six digits.", nameof(requested));
        return requested;
    }

    private static async Task WriteAsync(Stream stream, byte[] frame, CancellationToken token) =>
        await stream.WriteAsync(frame, token).ConfigureAwait(false);

    private static async Task RefuseAsync(Stream stream, RefusalReason reason, string message,
        CancellationToken token)
    {
        try
        {
            await stream.WriteAsync(SessionProtocol.Encode(SessionMessageType.Refused, 0,
                SessionMessages.Refused(reason, message)), token).ConfigureAwait(false);
        }
        catch (IOException) { }
        catch (OperationCanceledException) { }
    }

    private bool IsBlocked(IPAddress address)
    {
        lock (gate)
        {
            if (!failures.TryGetValue(address, out var record)) return false;
            if (DateTimeOffset.UtcNow - record.Last > BlockDuration)
            {
                failures.Remove(address);
                return false;
            }

            return record.Count >= MaxFailures;
        }
    }

    private void RecordFailure(IPAddress? address)
    {
        if (address is null) return;
        lock (gate)
        {
            failures.TryGetValue(address, out var record);
            failures[address] = new FailureRecord(record.Count + 1, DateTimeOffset.UtcNow);
        }
    }

    private void ClearFailures(IPAddress address)
    {
        lock (gate) failures.Remove(address);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Cancel();
        listener.Stop();
        try
        {
            await loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (SocketException) { }

        Task[] pending;
        lock (gate) pending = guests.ToArray();
        if (pending.Length > 0)
        {
            try
            {
                await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (TimeoutException) { }
            catch (OperationCanceledException) { }
        }

        certificate.Dispose();
        guestSlot.Dispose();
        refusalSlots.Dispose();
        stop.Dispose();
        SetStatus(RoomState.Stopped, "Room closed.");
    }

    private readonly record struct FailureRecord(int Count, DateTimeOffset Last);
}

public static class SessionCertificates
{
    /// <summary>Ephemeral self-signed certificate for one room. It is not trusted by Windows and is never installed.</summary>
    public static X509Certificate2 CreateEphemeral()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=PES Connector room", key, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            [new Oid("1.3.6.1.5.5.7.3.1")], false));

        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddDays(7));
        // Schannel needs a key handle that it can use for server authentication. The default
        // import creates a temporary user key that .NET deletes when this certificate is disposed.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null,
            X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
    }

    /// <summary>First 8 bytes of the certificate SHA-256 hash, as 16 uppercase hex characters.</summary>
    public static string Fingerprint(X509Certificate2 certificate) =>
        Convert.ToHexString(SHA256.HashData(certificate.RawData))[..16];
}
