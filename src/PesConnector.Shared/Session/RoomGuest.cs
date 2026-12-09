using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using PesConnector.Input;
using PesConnector.Session;

namespace PesConnector.Session;

/// <summary>
/// Guest side of the input room. It pins the host fingerprint when discovery supplied one,
/// proves the PIN, and sends only the latest controller state so a slow link cannot build a queue.
/// </summary>
public sealed class RoomGuest : IAsyncDisposable
{
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);

    private readonly TcpClient client;
    private readonly SslStream stream;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private readonly SemaphoreSlim signal = new(0, 1);
    private readonly Lock mailboxGate = new();
    private readonly Task readLoop;
    private readonly Task pingLoop;
    private readonly Task sendLoop;
    private GamepadState pending = GamepadState.Neutral;
    private bool hasPending;
    private ushort sequence;
    private long sendTimestamp;
    private int disposed;

    public string RoomId { get; }
    public string GuestName { get; }
    public string HostFingerprint { get; }
    public bool FingerprintPinned { get; }
    public ushort InputSlot { get; }
    public IPEndPoint HostEndPoint { get; }
    public long FramesSent => Interlocked.Read(ref framesSent);
    public long FramesDropped => Interlocked.Read(ref framesDropped);
    public double? RoundTripMs => rttValid ? Volatile.Read(ref rttMs) : null;
    public bool IsConnected => Volatile.Read(ref connected) == 1;

    private long framesSent;
    private long framesDropped;
    private double rttMs;
    private bool rttValid;
    private int connected = 1;

    public event EventHandler? Disconnected;

    private RoomGuest(TcpClient client, SslStream stream, IPEndPoint host, string roomId, string guestName,
        string fingerprint, bool pinned, ushort slot)
    {
        this.client = client;
        this.stream = stream;
        HostEndPoint = host;
        RoomId = roomId;
        GuestName = guestName;
        HostFingerprint = fingerprint;
        FingerprintPinned = pinned;
        InputSlot = slot;
        sendLoop = SendLoopAsync(stop.Token);
        readLoop = ReadLoopAsync(stop.Token);
        pingLoop = PingLoopAsync(stop.Token);
    }

    public static async Task<RoomGuest> ConnectAsync(IPEndPoint host, string roomId, string guestName, string pin,
        string? expectedFingerprint, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(pin)) throw new ArgumentException("Enter the room PIN.", nameof(pin));
        var client = new TcpClient(AddressFamily.InterNetwork);
        SslStream? ssl = null;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(HandshakeTimeout);
            await client.ConnectAsync(host.Address, host.Port, deadline.Token).ConfigureAwait(false);

            var pinOk = expectedFingerprint is not null;
            ssl = new SslStream(client.GetStream(), false, (_, certificate, _, _) =>
            {
                if (certificate is null) return false;
                using var remote = new X509Certificate2(certificate);
                var fingerprint = SessionCertificates.Fingerprint(remote);
                if (!pinOk) return true;
                return string.Equals(fingerprint, expectedFingerprint, StringComparison.OrdinalIgnoreCase);
            });

            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = "pes-connector",
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            }, deadline.Token).ConfigureAwait(false);

            var remoteCert = ssl.RemoteCertificate is null
                ? throw new AuthenticationException("The host presented no certificate.")
                : new X509Certificate2(ssl.RemoteCertificate);
            var fingerprint = SessionCertificates.Fingerprint(remoteCert);
            remoteCert.Dispose();

            if (expectedFingerprint is not null
                && !string.Equals(fingerprint, expectedFingerprint, StringComparison.OrdinalIgnoreCase))
                throw new AuthenticationException("The host certificate does not match the discovered room.");

            await ssl.WriteAsync(SessionProtocol.Encode(SessionMessageType.Hello, 0,
                SessionMessages.Hello(roomId, guestName)), deadline.Token).ConfigureAwait(false);

            var challengeFrame = await SessionProtocol.ReadAsync(ssl, deadline.Token).ConfigureAwait(false);
            if (challengeFrame.Type == SessionMessageType.Refused)
            {
                SessionMessages.TryReadRefusal(challengeFrame.Payload, out _, out var why);
                throw new InvalidOperationException(why.Length > 0 ? why : "The host refused the connection.");
            }

            if (challengeFrame.Type != SessionMessageType.Challenge
                || !SessionMessages.TryReadChallenge(challengeFrame.Payload, out var nonce, out var iterations))
                throw new SessionProtocolException("The host sent an unexpected challenge.");

            var proof = SessionMessages.ComputeProof(pin, nonce, iterations);
            await ssl.WriteAsync(SessionProtocol.Encode(SessionMessageType.Authenticate, 0,
                SessionMessages.Authenticate(proof)), deadline.Token).ConfigureAwait(false);

            var ready = await SessionProtocol.ReadAsync(ssl, deadline.Token).ConfigureAwait(false);
            if (ready.Type == SessionMessageType.Refused)
            {
                SessionMessages.TryReadRefusal(ready.Payload, out _, out var why);
                throw new InvalidOperationException(why.Length > 0 ? why : "The host refused the PIN.");
            }

            if (ready.Type != SessionMessageType.Ready || ready.Payload.Length != 2)
                throw new SessionProtocolException("The host did not confirm the pair.");

            var slot = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(ready.Payload);
            return new RoomGuest(client, ssl, host, roomId, guestName, fingerprint, pinOk, slot);
        }
        catch
        {
            if (ssl is not null) await ssl.DisposeAsync().ConfigureAwait(false);
            client.Dispose();
            throw;
        }
    }

    /// <summary>Stores the newest state. A slow link keeps the newest frame, never a backlog.</summary>
    public void Submit(GamepadState state)
    {
        lock (mailboxGate)
        {
            pending = state.Sanitized();
            hasPending = true;
        }

        if (signal.CurrentCount == 0) signal.Release();
    }

    private async Task SendLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await signal.WaitAsync(token).ConfigureAwait(false);
                GamepadState state;
                lock (mailboxGate)
                {
                    if (!hasPending) continue;
                    state = pending;
                    hasPending = false;
                }

                var seq = unchecked(++sequence);
                var ok = await TryWriteAsync(SessionProtocol.Encode(SessionMessageType.Input, seq,
                    state.ToBytes()), token).ConfigureAwait(false);
                if (ok) Interlocked.Increment(ref framesSent);
                else Interlocked.Increment(ref framesDropped);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { MarkDisconnected(); }
        catch (ObjectDisposedException) { }
    }

    private async Task<bool> TryWriteAsync(byte[] frame, CancellationToken token)
    {
        if (!await writeGate.WaitAsync(TimeSpan.FromSeconds(1), token).ConfigureAwait(false)) return false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(1));
            await stream.WriteAsync(frame, deadline.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            writeGate.Release();
        }
    }

    private async Task ReadLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var frame = await SessionProtocol.ReadAsync(stream, token).ConfigureAwait(false);
                switch (frame.Type)
                {
                    case SessionMessageType.Pong:
                        if (frame.Sequence == pingSequence)
                        {
                            var elapsed = (Environment.TickCount64 - sendTimestamp) / 1.0;
                            rttMs = Math.Max(0, elapsed);
                            rttValid = true;
                        }

                        break;
                    case SessionMessageType.Bye:
                    case SessionMessageType.Refused:
                        MarkDisconnected();
                        return;
                    default:
                        return;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { MarkDisconnected(); }
        catch (SessionProtocolException) { MarkDisconnected(); }
        catch (ObjectDisposedException) { }
    }

    private ushort pingSequence;

    private async Task PingLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
                var seq = unchecked(++pingSequence);
                sendTimestamp = Environment.TickCount64;
                if (!await TryWriteAsync(SessionProtocol.Encode(SessionMessageType.KeepAlive, seq,
                        ReadOnlySpan<byte>.Empty), token).ConfigureAwait(false))
                    continue;
            }
            catch (OperationCanceledException) { return; }
        }
    }

    private void MarkDisconnected()
    {
        if (Interlocked.Exchange(ref connected, 0) == 1)
            Disconnected?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try
        {
            await TryWriteAsync(SessionProtocol.Encode(SessionMessageType.Bye, 0, ReadOnlySpan<byte>.Empty),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }

        stop.Cancel();
        try
        {
            await Task.WhenAll(sendLoop, readLoop, pingLoop).WaitAsync(TimeSpan.FromSeconds(3))
                .ConfigureAwait(false);
        }
        catch (TimeoutException) { }
        catch (OperationCanceledException) { }
        await stream.DisposeAsync().ConfigureAwait(false);
        client.Dispose();
        signal.Dispose();
        writeGate.Dispose();
        stop.Dispose();
        MarkDisconnected();
    }
}
