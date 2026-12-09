# Continuation guide for the next agent

Read [AI-HANDOVER.md](AI-HANDOVER.md) first. This page describes the repository as it is
now and the next tasks in order.

## State on 2026-12-09

Verified locally:

- Release build of all three projects: zero warnings, zero errors.
- 21 regression checks pass; 22 with `PESC_LIVE_DISCOVERY=1` (live UDP broadcast seen on a
  real adapter).
- Loopback TLS room: PIN pair, input delivered, neutral frame on disconnect, wrong PIN
  refused, three failures block, second guest refused, fingerprint mismatch rejected.
- UI smoke at 1200×720 and 1024×600, eight pages, no exception.
- Self-contained win-x64 publish runs `--self-check`.

Not verified: two PCs, the game, Sunshine and Moonlight streaming, virtual pad delivery,
physical controller input, 125/150 % DPI, installer compilation and signing.

## Rules that must not be broken

1. Do not claim a working multiplayer session. Only a completed match by two independent
   players counts.
2. Do not add a status label that shows a value the app did not measure. Use "not
   measured", "not running", "not qualified".
3. Do not install, ship or drive a driver without owner approval and a signed, offline
   path. See [ADR-0002](ADR/0002-virtual-gamepad-gate.md).
4. Do not include game files, saves, private reports, PINs, key captures or local paths in
   commits or published output.
5. Keep the media stack external. The app carries input state only.

## Next tasks, in order

1. **Two-PC isolation and pairing test** (owner hardware). Follow
   [QUICKSTART.md](QUICKSTART.md). Record results in [TEST-RESULTS.md](TEST-RESULTS.md).
   This proves discovery, PIN pairing and refused-peer behavior across two machines.
2. **DPI and accessibility pass.** Run `--ui-smoke --size 1024x600` and a manual run at
   125 % and 150 %. Tab through every page, check focus rings and labels, fix any clipping.
3. **Controller backend decision.** With owner approval, test ViGEmBus on a spare PC as a
   PoC, or evaluate a Microsoft-signed transport. Then add one small adapter behind the
   existing single delivery point in the host input path. No other code must change.
4. **Streaming qualification.** With Sunshine and Moonlight installed, verify hardware
   H.264, audio, frame pacing and the Economy profile before the Balanced profile.
5. **Installer.** Install Inno Setup 6 with owner approval, compile
   `build/pes-connector.iss`, test install and uninstall on a clean image, and add a
   signature only with a certificate the owner owns.
6. **Performance measurement.** Add a measurement report for encode time, decode time,
   input-to-display latency and CPU/GPU/RAM on the weak host. Do not publish a speed claim
   without numbers.

## How the code fits together

| Area | File | Notes |
| --- | --- | --- |
| Adapter and route rules | `src/PesConnector.Shared/Networking/LanAddressing.cs` | Private IPv4 only, on-link route via `GetBestRoute` |
| Probe | `Networking/LanProbe.cs` | 42717, concurrent clients, 4-slot limit |
| Discovery | `Networking/RoomDiscovery.cs` | 42719, `RoomDirectory` expiry, untrusted input |
| Wire protocol | `Session/SessionProtocol.cs` | 6-byte header, 512-byte cap, PBKDF2 proof |
| Host | `Session/RoomHost.cs` | TLS, one guest, rate limit, neutral on loss |
| Guest | `Session/RoomGuest.cs` | fingerprint pin, newest-frame mailbox |
| Input model | `Input/GamepadState.cs` | 12-byte wire state, key map with deadzone |
| Delivery point for a pad backend | `RoomHost.InputReceived` | Single place to attach an adapter |
| Headless host and guest | `src/PesConnector/Cli/Headless.cs` | Console pair test; same room code as the UI |
| UI shell | `Ui/MainForm.cs`, `Ui/PageBase.cs`, `Ui/Theme.cs` | Eight pages, cards are one-column tables |
| Platform checks | `Platform/*.cs` | XInput read, opt-in key hook, detection, diagnostics |

## Gotchas found the hard way

- `SslStream` on Windows needs a certificate with a usable key. Import the self-signed
  certificate with a temporary user key; `EphemeralKeySet` fails the handshake.
- Nested `FlowLayoutPanel` rows inside an auto-sized card clip the last row. Cards are
  now `TableLayoutPanel` with an overridden collection that gives each child a row.
- `MaximumSize` on an auto-sized card does not limit height the way you expect. Use
  `MinimumSize` width only.
- The keyboard map must produce full-scale axis values, or the deadzone zeroes the axis.
- Truncated frames must become `SessionProtocolException`, not `EndOfStreamException`.
- Tests use loopback and a free port; keep them independent of the machine's adapters.

## Commands

```powershell
dotnet build src/PesConnector/PesConnector.csproj -c Release --warnaserror
dotnet run --project tests/PesConnector.Tests/PesConnector.Tests.csproj -c Release
src\PesConnector\bin\Release\net10.0-windows\PesConnector.exe --self-check
src\PesConnector\bin\Release\net10.0-windows\PesConnector.exe --ui-smoke --shot-dir $env:TEMP\pesc
src\PesConnector\bin\Release\net10.0-windows\PesConnector.exe --host --pin 123456
src\PesConnector\bin\Release\net10.0-windows\PesConnector.exe --guest --host 192.168.50.2 --pin 123456
powershell -File build/publish.ps1
```

Keep the working branch `feat/phase-1-lan-companion`, small commits, and the design of the
pull request. Do not force push or merge.
