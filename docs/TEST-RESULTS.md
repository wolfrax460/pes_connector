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
| Room | A busy host caps refusal handshakes; extra peers are closed at accept | peak at the cap, guest keeps its channel | peak 2, 10 of 12 peers dropped before TLS, guest frame delivered | VERIFIED |
| Delivery | Default pad backend writes nothing; a test backend receives frames and a neutral frame on leave | pass | pass, 0 backend failures | VERIFIED |
| Timing | Median, p95, max from an injected clock; empty window reads "not measured" | pass | pass | VERIFIED |
| Timing | Ring stays at 512 samples; backwards clock makes no huge interval | pass | pass | VERIFIED |

Total: **27 passed, 0 failed** on the owner's PC after the join-flow change in `67191f6`.
GitHub Actions run `48304128709` on `d57ba14` passed the 25 checks that existed then: the
refusal handshake cap and the pad backend delivery from this session. The join-flow change
added two checks for address-with-port parsing and pasted PINs. Run `48299889458` on
`1128323` passed 23 checks, before the timing checks. With `PESC_LIVE_DISCOVERY=1` on the
owner's PC: 22 passed earlier, before the timing checks were added.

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
| Form builds, eight pages render, no exception at 1200×720 | pass | pass, exit 0 | VERIFIED |
| Same at 1024×600 with scrolling | pass | pass, exit 0 | VERIFIED |
| Accessible name on every input | 0 missing | 0 problems from the built-in report | VERIFIED |
| Every interactive control reachable by Tab | 0 problems | 0 problems; navigation has tab order 0, pages 1 | VERIFIED |
| Layout check at 1200×720 and 1024×600 | no clipping | 0 problems | VERIFIED |
| Layout check at 125 % and 150 % | no clipping | 0 problems with page and font scale applied; rechecked at 1024×600 after the join-flow change | VERIFIED (simulated) |
| Real 125 % and 150 % display scale | legible | not performed | NOT TESTED |
| Text contrast against the palette | WCAG AA 4.5:1 for body text | one defect: white on `#087AFF` was 3.76:1; primary button is now `#0663D6` at 5.24:1 | VERIFIED (calculated) |
| Visual review of all eight pages | matches references | eight screenshots of each size inspected; Host, Network and Home looked at in detail | PARTIAL |

`--ui-smoke --shot-dir <folder>` writes one PNG per page, prints the tab order and accessible
names of every page, and returns exit code 1 if a name, a tab stop or the layout is wrong.
`--scale 1.25` or `--scale 1.5` enlarges every page and its fonts inside the same window. That
is the layout stress case at a higher display scale, not a real display setting: no Windows DPI
setting was changed. `--layout-report` prints measured card sizes and runs the same clipping
check.

Contrast values were calculated from the palette with the WCAG relative-luminance formula:
text on background 17.23:1, muted text on a card 7.21:1, cyan headings on a card 7.87:1,
warning 8.59:1, danger 5.38:1. Only the primary button failed, and it was changed.

## Build and packaging

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| GitHub Actions run `48304128709` on `d57ba14` | all steps pass | build, 25 checks, self-check, publish and artifact upload passed | VERIFIED |
| GitHub Actions run `48304144210` on `d57ba14` (pull request) | all steps pass | passed | VERIFIED |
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

The Host page and the Network page now show the same values under the label "Input arrival
interval", with the sentence that it is not input-to-display latency. Below 10 samples both
pages read "Not measured". A guest sees "Not measured here. The host measures guest input
arrival." The label was confirmed in the measured layout report of both pages; no live room
was open while a screenshot was taken, so the filled-in values were not seen on screen.

## Two-PC pairing on a phone hotspot (owner test, 2026-12-09)

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| Guest `ping` to host on the school network | replies | "Destination host unreachable" from the guest's own address | VERIFIED (blocked) |
| Pair with room over the Windows hotspot | pair | "Paired. Guest controls input slot 1." on host; room listed on guest | VERIFIED (owner screenshots) |
| Discovery on the hotspot | room visible | `sam room`, `192.168.137.1:42718`, 1/1 players | VERIFIED (owner screenshots) |
| Input frames, latency, video, gameplay | measured | not recorded | NOT TESTED |

Machine details, firewall settings and WAN state were not recorded. This is a pairing check only.

## Sunshine on the weak host (owner log, 2026-12-10)

Sunshine `2026.914.233613` run on the host laptop (Intel UHD, device id `9A78`, 1366x768 display).

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| Intel Quick Sync H.264 encoder opens | encoder found | `Found H.264 encoder: h264_qsv [quicksync]` | VERIFIED (encoder init only) |
| Intel Quick Sync HEVC encoder opens | encoder found | `Found HEVC encoder: hevc_qsv [quicksync]` | VERIFIED (encoder init only) |
| AV1 encoder | not required | `av1_qsv` unsupported on this GPU | VERIFIED (not available) |
| NVENC | not expected | not supported (Intel GPU only) | VERIFIED (not available) |
| Virtual gamepad | none installed | `ViGEmBus is not installed or running`, `No gamepad input is available` | VERIFIED (expected, ADR-0002) |
| Sunshine web UI | opens on port 47990 | `Fatal: HTTP interface failed to initialize` (`credentials/cakey.pem` could not be opened) | FAILED, under investigation |

Encoder initialisation is not a performance result. Encode time, frame pacing, CPU load and
latency are NOT TESTED. A first run without administrator rights also logged
`Permission denied` for `C:\Program Files\Sunshine\config`.

## Sunshine + Moonlight desktop stream on a phone/Windows hotspot (owner report, 2026-12-10)

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| Sunshine web UI after clearing an empty `credentials` folder and starting from the Start Menu as administrator | page opens | opened; pending pairing request from the guest at `192.168.137.94` | VERIFIED (owner screenshot) |
| Moonlight PIN pairing with Sunshine | paired | paired | VERIFIED (owner report) |
| Moonlight shows the host desktop on the guest and the guest controls the host | stream runs | stream runs; owner used the host from the guest PC | VERIFIED (owner report) |
| Video quality, frame rate, latency, CPU/GPU load, audio | measured | not recorded | NOT TESTED |
| PES 2017 through Sunshine, Player 2 gamepad, full match | match completes | not performed | NOT TESTED |

The Sunshine first-run failure came from a `credentials` folder left empty by a launch without
write permission. Sunshine logged that `sunshine.exe` must be started from the Start Menu shortcut,
not run manually. While streaming, the guest controls the host's whole desktop: acceptable for this
test with a trusted person only.

## Launching the game through Sunshine (owner report, 2026-12-10)

| Check | Expected | Observed | Status |
| --- | --- | --- | --- |
| Sunshine starts the game from its application list | game process starts | The game window appeared. Earlier attempts failed with `Failed to launch process: 2` (wrong dash character in the command path) and `267` (wrong dash in the working directory); both were configuration errors, not Sunshine faults. | VERIFIED (owner report, Sunshine log) |
| Game reaches its menu | menu | The game showed its own licence/activation dialog (error code `88500005`) asking for a code from the publisher's support site | BLOCKED |
| Full match, Player 2 gamepad, streaming quality | measured | not performed | NOT TESTED |

The activation dialog belongs to the game, not to PES Connector or Sunshine. This project does not
bypass licence or activation checks (see the handover rules). The machine-specific request code
shown by that dialog must not be committed or posted. The authorized launch path (STATUS blocker 2)
remains unresolved. Sunshine's launch settings were verified with the game's executable untouched
(size and modified date unchanged).
