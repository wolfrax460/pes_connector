# Test results — Phase 1 input room

Validation date **2026-12-09 (Africa/Kigali)**. Machine: the owner's Windows 11 laptop
(SDK 10.0.401 and 10.0.102, runtime 10.0.12, four eligible IPv4 addresses).

Status words: VERIFIED, DOCUMENTED, INFERRED, UNKNOWN, NOT TESTED, BLOCKED.

## Automated regression suite

Command:

```powershell
dotnet run --project tests/PesConnector.Tests/PesConnector.Tests.csproj -c Release
```

| Group | Check | Expected | Observed | Status |
| --- | --- | --- | --- | --- |
| Addressing | Private, link-local, loopback literals accepted | accept | accept | VERIFIED |
| Addressing | Public, reserved, non-literal input rejected | reject | reject | VERIFIED |
| Addressing | Same-link rejects gateway, network, broadcast, /32 | reject | reject | VERIFIED |
| Probe | Loopback handshake, invalid request, restart | pass | pass | VERIFIED |
| Probe | Silent peer cannot stall the listener | pass under 2.5 s | pass | VERIFIED |
| Probe | Timeout, caller cancellation, invalid reply | distinct errors | distinct errors | VERIFIED |
| Discovery | Message round trip and name sanitizing | pass | pass | VERIFIED |
| Discovery | Bad version, id, port, occupancy, fingerprint, field count, source | reject | reject | VERIFIED |
| Discovery | Directory dedupe and expiry | 1 room, then 0 | 1 room, then 0 | VERIFIED |
| Discovery | Live broadcast on a real adapter | room visible | room visible on `192.168.56.1` | VERIFIED (opt-in) |
| Protocol | Frame round trip; bad version, type, length, truncation | reject | reject | VERIFIED |
| Protocol | Hello, challenge, refusal validation; bounded names | pass/reject | pass/reject | VERIFIED |
| Protocol | PIN proof determinism and PIN sensitivity | pass | pass | VERIFIED |
| Input | State wire round trip and hostile value clamping | pass | pass | VERIFIED |
| Input | Key map, deadzone, duplicate removal, clamp | pass | pass | VERIFIED |
| Settings | Save/load, corrupt file fallback, clamps | pass | pass | VERIFIED |
| Profiles | Every profile described; payload estimate | pass | pass | VERIFIED |
| Room | TLS + PIN pairing, input delivered, neutral on leave | pass | pass | VERIFIED |
| Room | Wrong PIN refused; three failures block the peer | pass | pass | VERIFIED |
| Room | Second guest refused; manual wildcard join works | pass | pass | VERIFIED |
| Room | Mismatched fingerprint rejected before pairing | pass | pass | VERIFIED |
| Room | Announcement reflects live state | pass | pass | VERIFIED |
| Timing | Median, p95, max from an injected clock; empty window reads "not measured" | pass | pass | VERIFIED |
| Timing | Ring stays at 512 samples; backwards clock makes no huge interval | pass | pass | VERIFIED |

Total: **23 passed, 0 failed** (GitHub Actions run `48299889458` on `1128323`). With `PESC_LIVE_DISCOVERY=1` on the owner's PC: 22 passed earlier, before the two timing checks were added.

Defects found and fixed in this session:

1. The probe accept loop handled one peer at a time, so a silent peer stalled the
   listener for two seconds. Connections now run concurrently with a limit of four.
2. A truncated frame surfaced as `EndOfStreamException`. It is now a
   `SessionProtocolException`, so a peer cannot crash the room with a short frame.
3. The guest key map wrote a raw `-1` axis, which the deadzone then zeroed. Directions now
   produce full-scale axis values.
4. The ephemeral certificate import was rejected by Schannel during the TLS handshake.
   The certificate now imports with a temporary user key that .NET removes on dispose.
5. Card height and nested rows clipped controls at 1024×600. Cards are now one-column
   tables with measured rows.
6. A busy host refused a second guest with a plain-text frame on a TLS port, so the guest
   saw a handshake error instead of a reason. The refusal now arrives inside the TLS
   session and names the reason (`The host already has a guest.`).
7. The headless mode test found that the guest option `--host <ip>` was read as the host
   mode. The mode is now the first argument only.

## Headless host and guest (two processes on one PC)

Commands (Release build, loopback adapter, fixed PIN):

```powershell
.\PesConnector.exe --host --adapter 127.0.0.1 --port 43319 --pin 123456 --no-discovery --seconds 25
.\PesConnector.exe --guest --host 127.0.0.1 --port 43319 --pin 654321 --name "Guest PC" --seconds 3
.\PesConnector.exe --guest --host 127.0.0.1 --port 43319 --pin 123456 --name "Guest PC" --seconds 6
```

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| Host prints room id, PIN, address and fingerprint | printed | `ROOM id=779DC599 pin=123456 fingerprint=6F9B460F2502098B`, `LISTEN address=127.0.0.1:43319` | VERIFIED |
| Wrong PIN | refusal with a reason, exit 1 | `PAIR failed: Wrong room PIN.`, exit 1 | VERIFIED |
| Correct PIN | pair, exit 0 | `PAIRED ... slot=1`, exit 0 | VERIFIED |
| Input frames cross the channel | counters rise, no drops | guest 214 sent, host 214 received, 0 dropped | VERIFIED |
| Host applies guest state | axes follow the pattern | `LX 19563 LY -19563`, then `[no buttons]` after leave | VERIFIED |
| Guest leaves | host returns to listening with neutral input | `The guest left.`, neutral state | VERIFIED |
| Two PCs over a switch | pair and frames | loopback only | NOT TESTED |

This proves the pairing and input transport with two processes. It does not prove a match,
a physical pad, guest keyboard delivery, streaming or gameplay latency.

## UI smoke and layout

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| Form builds, eight pages render, no exception at 1200×720 | pass | pass | VERIFIED |
| Same at 1024×600 with scrolling | pass | pass | VERIFIED |
| Keyboard focus reaches navigation and card controls | pass | navigation uses real buttons with tab stops; full review not done | PARTIAL |
| 125 % and 150 % DPI | legible | not performed | NOT TESTED |
| Contrast, accessible names | labels present | most inputs carry `AccessibleName`; audit not done | PARTIAL |
| Visual review of all eight pages | matches references | screenshots inspected for layout; not every page reviewed | PARTIAL |

`--ui-smoke --shot-dir <folder>` writes one PNG per page. `--layout-report` prints measured
card sizes for layout regression checks.

## Build and packaging

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| GitHub Actions run `48290149328` on `2ecc127` | all steps pass | build, tests, self-check, publish and artifact upload passed | VERIFIED |
| Release build, all projects | 0 warnings, 0 errors | 0/0 | VERIFIED |
| Self-contained win-x64 publish | runs without .NET installed | 224 files, `--self-check` works, published guest paired with the published host | VERIFIED |
| Installer compiled | setup file | Inno Setup 6 not installed | BLOCKED |
| Installer signed | trusted signature | no certificate available | BLOCKED |
| Clean install and uninstall on a fresh Windows image | pass | not performed | NOT TESTED |

## Two-PC and gameplay

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| Discovery across two PCs on one switch | rooms visible | only same-PC broadcast tested | NOT TESTED |
| Pairing across two PCs | pair | loopback only | NOT TESTED |
| Guest input stamped by a signing backend into the game | pad visible in game | no approved backend | BLOCKED |
| Sunshine capture, Moonlight decode, audio | session runs | not installed | NOT TESTED |
| Both players control opposite teams for a full match | match completes | not performed | NOT TESTED |
| Probe RTT, control RTT, frames, adapter bytes | values shown | values shown locally | VERIFIED (local only) |
| Gameplay latency, frame pacing, encode/decode times, CPU/GPU/RAM | measured | not measured | NOT TESTED |
| Zero WAN bytes during a match | measured | not measured; manual checklist only | NOT TESTED |

**No two-player match has been performed. Multiplayer is not proven.**

## Hardware and environment limits

- No physical controller was connected, so XInput read-out is unverified with real
  hardware.
- Only one PC was available; the second-PC steps are in [QUICKSTART.md](QUICKSTART.md).
- Intel Quick Sync synthetic H.264 encode was verified in the earlier report; real
  capture through Sunshine is not tested here.

## Input arrival timing (new)

`RoomHost.FrameTiming` reports median, p95 and max gap between accepted guest frames, and the headless host summary prints them (`arrival=not-measured` under 10 samples). These are **host-side arrival intervals only**. They are not input-to-display latency and must not be shown as gameplay latency. Real two-PC values are NOT TESTED.
