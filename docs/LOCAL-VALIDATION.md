# Phase 1 local validation

Validation date **2026-12-09 (Africa/Kigali)**. The Phase 0 reports guide this test. The table tracks the checks performed and the separate gates for a two-PC match.

## Windows build

| Check | Result |
| --- | --- |
| SDK and runtime | **PASS.** .NET SDK `10.0.401` was selected. The host has .NET and Windows Desktop Runtime `10.0.12`. The app targets `net10.0-windows`. The console test project targets `net10.0`. |
| Incoming branch at `0125bec` | **PASS.** Release build succeeded with zero warnings and zero errors. Existing automated IPv4 and loopback test passed. |
| Revised diagnostic and initial WinForms changes | **PASS.** An intermediate Release build succeeded with zero warnings and zero errors. The expanded regression suite passed on the diagnostic changes present at that time. |
| Local Release build and tests | **PASS.** The Windows runner resumed after previously reporting error `-1058406399`. The updated WinForms project built with zero warnings and zero errors. All four console regression groups passed. |

Reproduce from the repository root.

```powershell
dotnet build src/PesConnector/PesConnector.csproj -c Release --nologo
dotnet run --project tests/LanProbe.Tests/LanProbe.Tests.csproj -c Release
git diff --check
```

## Adapter and diagnostic protocol

| Check | Result |
| --- | --- |
| OS adapter evidence | **PASS.** Read-only Windows queries found three eligible active IPv4 addresses classified as one Wi-Fi and two Ethernet-type addresses. A separate native Windows preflight verified a non-default on-link route and source/interface match and confirmed Winsock accepted an explicit outgoing interface, one-hop TTL and a local bind. The preflight made no peer connection. |
| WinForms adapter enumeration | **PASS.** An intermediate build showed a read error and an empty list. The updated build skips an unreadable interface. The dropdown matched the Windows IPv4 list at test time, with four eligible addresses in the final run, and refresh worked at 400×460. [Documented .NET IPv4 metadata behavior](https://github.com/dotnet/runtime/issues/111487) |
| IPv4 and route eligibility | **PASS for automated address checks.** Covers canonical dotted decimal, private and usable link-local addresses, loopback, public and reserved ranges, hostnames, shorthand, hex and padded octets, same-subnet checks, network and broadcast address exclusion, and /31 peers. Multiple live routes remain a two-PC validation case. |
| TCP loopback | **PASS.** Request/reply completed on `127.0.0.1` with nonnegative timing. Invalid requests produced no reply. The next valid probe succeeded. Timeout, caller cancellation and unexpected reply paths surfaced distinct results. The listener tolerated repeated disposal and restarted on the same port. |
| Two-PC diagnostic connection | **PENDING.** Loopback bypasses the native LAN route checks. The read-only binding check cannot prove reachability or routing between two PCs. Same-network addresses and physical WAN isolation must be checked on both endpoints. |

Changes address the prototype's private-address-only routing rule, repeated-disposal failure, timeout reporting, ambiguous adapters, and the false listening status after listener termination. The probe uses a direct Windows route and a constrained outgoing interface. It still runs an unauthenticated diagnostic. Firewall scope and physical isolation remain separate test requirements. [Windows route API](https://learn.microsoft.com/en-us/windows/win32/api/iphlpapi/nf-iphlpapi-getbestroute) · [Winsock socket options](https://learn.microsoft.com/en-us/windows/win32/winsock/ipproto-ip-socket-options)

## Host H.264 preflight

**PASS for synthetic input.** FFmpeg selected a hardware Quick Sync session on Intel UHD Graphics through D3D11 and encoded all 150 synthetic 854×480 frames at 30 FPS with a 1.5 Mbps target and NV12 input. The output went to the null muxer. An initial FFmpeg check using explicit texture upload failed at D3D11 frame allocation. The successful invocation used system-memory input to the hardware encoder. Sunshine capture, guest decoding and game performance remain untested.

```powershell
ffmpeg -hide_banner -init_hw_device 'qsv=qs:hw,child_device_type=d3d11va' -f lavfi -i 'testsrc2=size=854x480:rate=30' -t 5 -pix_fmt nv12 -an -c:v h264_qsv -b:v 1500k -f null -
```

## Game executable picker and layout

**PASS.** Windows UI smoke testing verified normal startup and exit, adapter enumeration, and refresh at 400×460. The UI wraps its controls and scrolls at smaller sizes. The test selected two zero-byte fixtures called `PES2017.exe` and `FC 2026.exe` and verified the displayed basename and compatibility warning for each. Cancel preserved both the initial state and a previous selection. The fixture files stayed empty.

To reproduce, use two empty files with the same names in a temporary folder. Open the picker and cancel before and after selecting a fixture. Only the companion app and its file dialog need to launch.

## Controller backend and two-PC match

| Gate | Result |
| --- | --- |
| Release and installer review | **PASS.** Official Sunshine `v2026.914.233613` and Moonlight PC `v6.2.0` release information reviewed. ViGEmBus `v1.22.0` official installer SHA-256 matched the published manifest and Authenticode reported a valid publisher signature. Driver catalog, installed driver and cold offline provisioning remain pending. [Dependency review](CONTROLLER-BACKEND.md) |
| Second PC | **Available per the test operator.** The current shared internet connection can be used for preparation. It does not establish that WAN is absent. |
| Approvals and setup | **PENDING.** Confirm an isolated Ethernet window, scope necessary network or firewall changes separately, and confirm a signed backend for test use. Only the inspected modded game is currently available. A verified authorized launch path is required for the gameplay test. |
| 480p30 hardware H.264, physical guest pad, separate teams and completed match | **BLOCKED for gameplay.** A two-PC match awaits a verified authorized host game. An isolated desktop-only session can qualify video, pairing and controller enumeration separately after approval. |
| Offline PIN pairing, unpaired rejection, neutral input and reconnect | **PENDING.** Test on the isolated link after verifying the actual backend and controller slots. |
| Latency, memory, frame drops, codec use, link traffic, and zero WAN gameplay bytes | **PENDING.** The only measured TCP request/reply was loopback. No stream or match performance numbers were collected. |

## Next implementation tasks

1. With approval, run the [isolated desktop qualification](PHASE-1.md#desktop-qualification-while-the-game-is-blocked) on both machines.
2. Verify an authorized game launch path and run the isolated Ethernet match. Report preprovisioned offline play separately from fresh offline controller setup.
3. Qualify a maintained signed backend for offline first-use. Use the experimental results to decide whether to add streaming setup and controller UI.
