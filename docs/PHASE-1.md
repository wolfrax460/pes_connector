# Phase 1 — Offline match qualification

> **Update 2026-12-09.** The companion now has a private room on TCP 42718, subnet
discovery on UDP 42719, a PIN pairing flow, a validated input channel and a guest keyboard
map. The two-PC match is still pending, and no signed virtual pad backend is wired, so
guest input does not reach the game. Step 3 below now uses the app's own room instead of
the diagnostic probe; the probe remains a separate reachability check. See
[ARCHITECTURE.md](ARCHITECTURE.md) and [STATUS.md](STATUS.md).

The two-PC match remains **pending**. See the [single-PC validation results](LOCAL-VALIDATION.md) and [controller backend review](CONTROLLER-BACKEND.md). This repository contains original companion code and sanitized testing documentation.

## Scope
The supplied installation is a PES 2017 FC 2026 patch with Direct3D 9, DirectInput and XInput evidence. No supported native LAN mode was established. Use an authorized host game and a separately installed, approved Sunshine/Moonlight stack; no executable patching or server emulation. Do not launch unsigned or unverified game binaries. The guest does not need a second game installation.

## First two-PC test
1. On trusted Windows PCs, obtain official packages and verify the exact release and signatures. Separately approve a compatible signed virtual gamepad backend; document licensing and offline provisioning. Do not disable driver signature enforcement or antivirus. If no approved backend is available, stop at video-only testing and mark input blocked.
2. Connect the PCs directly or through an isolated Ethernet switch with no WAN uplink. With approval, give both PCs addresses in the same subnet if needed and leave the test link without a default gateway. Check IPv4 and IPv6 paths on both machines. Disconnect alternate uplinks with the owner's consent. Keep the firewall enabled and obtain approval for any necessary app rule, scoped to the test interface and peer. Keep port forwarding and UPnP disabled.
3. Run the companion on both PCs. Host selects its private IPv4 adapter and starts the diagnostic probe; guest enters that address and tests reachability. Stop the probe when finished. This request/reply timing is not gameplay latency, authentication or proof of WAN isolation.
4. In the authorized game, confirm two separate physical controls work in Exhibition. Record the baseline frame rate. Configure Sunshine according to its official instructions and pair Moonlight with the host's approval via the documented PIN flow. Use manual host IP, disable WAN exposure, UPnP, and guest mouse/keyboard forwarding. Test only on a trusted LAN.
5. Start with a wired physical guest pad, an Xbox 360 virtual pad on the host, and 480p30 H.264 SDR with hardware encode and decode. Start around 1.5 Mbps of video. Verify the active codecs in diagnostics. Complete an Exhibition match and check that both players control opposing teams and see the same result. Check at least 30 alternating actions and 10 simultaneous actions.
6. Test an unpaired client (must be refused), controller neutralization on disconnect, reconnection, host revocation, cold restart with WAN still absent. Record any failures. Guest keyboard-to-gamepad mapping is a separate subsequent test.
7. Compare input-to-display median and p95 with a camera and a host-only baseline. Record frame losses, encode and decode, CPU/GPU/RAM, directional link bytes and Ethernet RTT. Proposed gates are p95 input-to-display latency of at most 130 ms at 30 FPS, p95 Ethernet RTT of at most 10 ms, and at most 1% network-lost frames and at most 1% jitter drops. During reconnect tests, check for neutral input within 250 ms and return to the same slot within 15 seconds in three trials. Verify WAN absence and record successful WAN bytes separately from any attempted connections.
8. After Ethernet passes, separately test a router without WAN, phone hotspot with mobile data off, and Windows hotspot. Report isolation/firewall issues and repeat connection and match tests.

## Desktop qualification while the game is blocked

With approval and the same isolated network, stream a clean test desktop using the pinned Sunshine and Moonlight releases. Keep guest keyboard and mouse forwarding disabled. Record fresh local pairing, hardware encode and decode, link bytes, frame drops and reconnect. Video and audio alone can be checked before a virtual gamepad is approved. Check Windows gamepad enumeration and neutral state only after a signed backend is approved and verified. Keep these results separate from Exhibition and team assignment.

## Test record
| Gate | Result |
| --- | --- |
| Windows build and loopback probe | See [single-PC validation](LOCAL-VALIDATION.md) |
| Two-PC isolated Ethernet probe | Not tested |
| Approved game launch and two local controls | Not tested |
| Video/audio at 480p30 | Not tested |
| Independent guest gamepad, full match | Not tested |
| Pairing rejection, revocation, neutral input on loss | Not tested |
| Cold restart and reconnect without WAN | Not tested |
| Zero WAN gameplay bytes | Not tested |
| Offline first-use signed controller provisioning | Blocked until qualified |
| Hotspots and keyboard mapping | Not tested |

Current Sunshine Windows controller dependencies require independent qualification: the ViGEmBus project is archived; other backends may require licensing/activation. A preactivated driver may prove gameplay without proving offline first-use. No driver is bundled or selected by this prototype.

References:
- https://docs.lizardbyte.dev/projects/sunshine/latest/
- https://github.com/moonlight-stream/moonlight-qt
- https://github.com/moonlight-stream/moonlight-docs/wiki/Setup-Guide

## Release gate
Do not implement automatic stream launch, input injection, matchmaking or publish a player-ready installer until the two-PC match and controller qualification have passed. Preserve the design mockups as a later UI goal. No silent WAN fallback, public listener, cloud account or remote input without host authorization.
