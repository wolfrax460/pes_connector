# PES Connector architecture

Date **2026-12-09**. This document describes what the code does now, not a plan.

## Layers

```
src/PesConnector.Shared  (net10.0, no UI)
  Networking/LanAddressing.cs   adapter list, private IPv4 rules, on-link route check
  Networking/LanProbe.cs        port 42717 diagnostic request/reply (unauthenticated)
  Networking/RoomDiscovery.cs   port 42719 UDP announce + browse, TTL directory
  Session/SessionProtocol.cs    framing, message codecs, PIN proof, limits
  Session/RoomHost.cs           TLS server, one guest, input validation, neutral on loss
  Session/RoomGuest.cs          TLS client, fingerprint pin, newest-frame mailbox
  Input/GamepadState.cs         wire state, sanitizing, guest keyboard map
  Settings/AppSettings.cs       JSON settings with tolerant load and clamping
  Games/GameCatalog.cs          read-only executable inspection

src/PesConnector  (net10.0-windows, WinForms)
  Ui/MainForm.cs                header, left navigation, status bar
  Ui/PageBase.cs, Theme.cs      layout, palette, cards, rows
  Pages/*.cs                    Home, Host, Join, Game setup, Controllers,
                                Network status, Settings, About
  Platform/*.cs                 XInput read, key capture, detection, diagnostics
  Program.cs                    UI, --ui-smoke, --shot, --shot-dir, --size,
                                --layout-report, --self-check

tests/PesConnector.Tests        loopback and in-memory regression suite
```

The media stack is deliberately **outside** this application. Sunshine encodes on the
host; Moonlight decodes on the guest. This app never captures or encodes video.

## Ports

| Port | Protocol | Purpose | Authentication |
| --- | --- | --- | --- |
| 42717 | TCP | Diagnostic probe | None. Fixed request and reply only. |
| 42718 | TCP | Input room | TLS 1.2/1.3 with a per-room self-signed certificate, then a PIN proof. |
| 42719 | UDP | Room discovery | None. Announcement only; no trust is given to it. |

All sockets bind to a selected local IPv4 address and, on Windows, the outgoing
interface is pinned with `IP_UNICAST_IF` and a one-hop TTL. No code sends to a gateway.

## Input room handshake

1. Guest connects to the host address on port 42718 and completes TLS. A guest that
   learned the room from discovery pins the certificate fingerprint (first 8 bytes of the
   certificate SHA-256, shown as 16 hex characters). A manual join has no fingerprint and
   relies on the PIN plus the fingerprint shown on both screens.
2. Guest sends `Hello(roomId, guestName)`. A manual join uses the wildcard room id
   `00000000`. The room id is not a secret.
3. Host replies `Challenge(iterations, nonce)`, 32 random bytes.
4. Guest computes `PBKDF2-HMAC-SHA256(pin, nonce, 60000, 32)` and sends `Authenticate`.
5. Host compares in constant time, then sends `Ready(inputSlot)` or `Refused(reason)`.
6. Guest sends `Input` frames with a 16-bit sequence number. The host keeps the newest
   sequence, caps the rate at 240 frames per second, validates the 12-byte payload and
   raises the state. `KeepAlive`/`Pong` measure a control round trip.
7. On disconnect, idle timeout (20 s), error or `Bye`, the host raises one neutral state so
   no control stays pressed.

Failed PIN attempts are counted per address. Three failures block that address for ten
minutes. A second guest is refused while one is paired.

## Wire limits

- Frame header 6 bytes, payload at most 512 bytes, so at most 518 bytes per frame.
- Names are at most 32 UTF-8 bytes and must decode as strict UTF-8 without control
  characters.
- Discovery messages are at most 512 bytes; the source address is used, never a claimed
  address field.
- Input state is exactly 12 bytes; triggers are bytes, axes are signed 16-bit.

## Privacy and safety

- No telemetry, no account, no cloud call, no relay.
- Settings and optional reports are written under `%LOCALAPPDATA%\PesConnector`.
- Reports mask addresses and omit the PIN, key captures, payloads and file paths.
- Guest key capture is opt-in, reads only bound keys, never swallows keys, never writes
  text, and stops when the room is left, capture is cleared, or the app exits.
- The app does not patch the game, bypass licensing or driver signing, change Windows
  security, forward ports, or install drivers.
- The self-signed room certificate is never installed into a Windows trust store.

## Known weaknesses (deliberate, documented)

- A 6-digit PIN has about 20 bits. Online guessing is rate limited and blocked, but the PIN
  is not a strong long-term secret. A release build needs a longer code or an out-of-band
  fingerprint check as the primary check.
- Discovery is unauthenticated. A hostile peer can advertise a room, but pairing still
  needs the PIN and, for a discovered room, the matching fingerprint.
- The input room carries controller state only. It cannot run commands, open files or
  read the filesystem.
- The diagnostic probe is unauthenticated by design and must stay on a trusted LAN.
