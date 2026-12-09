# Phase 1 — Offline match qualification

Status: NOT TESTED. Based on the supplied Phase 0 research summary and master report. This repository contains only original companion code; no game binaries, assets, saves, machine-specific paths or third-party installers.

## Scope
The supplied installation is a PES 2017 FC 2026 patch with Direct3D 9, DirectInput and XInput evidence. No supported native LAN mode was established. Use an authorized host game and a separately installed, approved Sunshine/Moonlight stack; no executable patching or server emulation. Do not launch unsigned or unverified game binaries. The guest does not need a second game installation.

## First two-PC test
1. On trusted Windows PCs, obtain official packages and verify the exact release and signatures. Separately approve a compatible signed virtual gamepad backend; document licensing and offline provisioning. Do not disable driver signature enforcement or antivirus. If no approved backend is available, stop at video-only testing and mark input blocked.
2. Connect the PCs via an isolated Ethernet cable/switch with no WAN, or configure private IPv4 addresses on that isolated network if necessary. Disable unrelated network paths for the experiment with the owner's consent. Keep the host firewall enabled. If required, allow the probe only on the selected private interface/subnet, not public networks; no port forwarding or UPnP.
3. Run the companion on both PCs. Host selects its private IPv4 adapter and starts the diagnostic probe; guest enters that address and tests reachability. Stop the probe when finished. This request/reply timing is not gameplay latency, authentication or proof of WAN isolation.
4. In the authorized game, confirm two separate physical controls work in Exhibition. Record the baseline frame rate. Configure Sunshine according to its official instructions and pair Moonlight with the host's approval via the documented PIN flow. Use manual host IP, disable WAN exposure, UPnP, and guest mouse/keyboard forwarding. Test only on a trusted LAN.
5. Start at 480p30 H.264 and a physical guest gamepad. Verify hardware encoding/decoding rather than assume it. Test that both players control independent sides and complete a whole match.
6. Test an unpaired client (must be refused), controller neutralization on disconnect, reconnection, host revocation, cold restart with WAN still absent. Record any failures. Guest keyboard-to-gamepad mapping is a separate subsequent test.
7. Compare input-to-display median/p95 (e.g. frame-count video method), frame drops, encoding/decoding, CPU/GPU/RAM, network throughput and latency. Verify no WAN route and record relevant network counters or capture metadata. Never equate local bytes with mobile data.
8. After Ethernet passes, separately test a router without WAN, phone hotspot with mobile data off, and Windows hotspot. Report isolation/firewall issues and repeat connection and match tests.

## Test record
| Gate | Result |
| --- | --- |
| Windows build and loopback probe | Pending CI/local confirmation |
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
