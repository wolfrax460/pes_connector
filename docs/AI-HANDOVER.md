# PES Connector — AI engineering handover

You are the new lead engineer. Continue the existing project rather than restarting. Act as a senior Windows, C#/.NET, LAN networking, media streaming, gamepad interoperability, security, performance, UI/UX and release engineer. Implement and test real features; do not invent test results.

## 1. Start here
Repository: https://github.com/wolfrax460/pes_connector
Branch: feat/phase-1-lan-companion
Draft PR: https://github.com/wolfrax460/pes_connector/pull/1
Original source is MIT. The repository is public.
Baseline before handover: 0125becb785e2c0d78d719337b2f7088ffde45ea. GitHub reported successful push workflow 48234530859; check current logs and branch state. Gameplay remains untested.

Read README.md, docs/BUILD.md, docs/PHASE-1.md, docs/RESEARCH-SUMMARY.md and docs/design/README.md. Read every original Phase 0 report in D:\pes_connector_research or the separately supplied private ZIP. View the original PNG mockups and logo in that ZIP; repository vector references are also provided. Preserve user changes. No force pushes or merge without review.

```powershell
git clone https://github.com/wolfrax460/pes_connector.git
cd pes_connector
git fetch origin
git switch feat/phase-1-lan-companion
dotnet --list-sdks
dotnet build src/PesConnector/PesConnector.csproj -c Release
dotnet run --project tests/LanProbe.Tests/LanProbe.Tests.csproj -c Release
dotnet run --project src/PesConnector/PesConnector.csproj
```

## 2. Product mission
Two people on separate Windows laptops should be able to play one PES 2017 FC 26 Exhibition match on an offline LAN, a Wi-Fi router with WAN unplugged, a phone hotspot with mobile data disabled, a Windows hotspot or Ethernet. No internet bundle, mandatory account, cloud, relay, external server or online activation during gameplay. Clean first-use offline provisioning with staged installers is a separate release gate. Guest should not require a second game copy in the streaming architecture. Two independent controls, physical gamepads first then guest keyboard mapping. Support weak PCs; target 4–8 GB machines and validate supported OS versions. Optional WAN play later requires actual data; never imply different locations can communicate without a link.

## 3. Research and architecture
Phase 0 static read-only investigation is complete. Target is YosfX FC 2026 Free Edition for PES 2017; two different x86 images report PES 2017 Online Warriors 1.03.00, unsigned. Exact patch point release, Data Pack and authorized provenance remain unknown. FOX Engine documented; D3D9, DirectInput 8 and XInput 1.3 imports observed. Official PC online service ended. No supported LAN/direct-IP mode established; VPN cannot create missing game sessions. Community interoperability is unqualified; no supported state API for two independently synchronized simulations.
Select architecture C provisionally: one authorized host runs the existing game; Sunshine captures and encodes video/audio; Moonlight guest decodes and sends gamepad state; approved signed virtual controller maps to a separate local player. Host retains own physical input. Keep media stack external to .NET shell. Do not modify game files or bypass DRM.

## 4. What already exists
.NET 10 WinForms, Program.cs, MainForm.cs, src/Shared/LanProbe.cs, tests/LanProbe.Tests, GitHub Actions Windows CI. Select local IPv4 adapter, TCP probe port 42717, fixed PESC1PING/PESC1PONG exchange, RTT, manual executable picker. Loopback/classification smoke tests. Picker only shows filename, no compatibility verification or persistence. Probe is unauthenticated diagnostics, not a game room. No automatic discovery, streaming, controller integration, real WAN measurement, full UI or installer. Do not fake status indicators or announce multiplayer success.

## 5. Phase 1 — actual offline proof
Audit existing code first: cancellation, listener disposal, timeout, malformed messages, resource limits, multi-adapter routes, accurate statuses and tests. Fix bugs and check CI. Read original 07-PROOF-OF-CONCEPT-PLAN.md. Stage compatible official Sunshine/Moonlight packages and approved signed backend, record versions, hashes/signatures and licenses. Ask owner before system changes, driver installation, firewall changes and authorized game launch. Do not launch unverified binaries.
1. Verify two local physical devices in authorized Exhibition, opposite teams, simultaneous control. Record local baseline frame pacing and device assignment. Preserve saves/settings.
2. Connect two PCs through isolated Ethernet or switch. No WAN uplink or alternate routes; if required use private test subnet with no gateway/DNS and verify IPv6 routes. Keep Windows Firewall enabled; scope approved rules to test interface/peer. Run diagnostic probe. A private address alone is not proof of no WAN.
3. Follow official Sunshine instructions; disable UPnP, WAN forwarding, relays and guest desktop keyboard/mouse. Keep administration loopback only and protected. Require supported LAN encryption. Pair fresh Moonlight using locally approved PIN, manual local IP if necessary. Confirm unpaired client rejected.
4. Start 480p30 H.264 SDR about 1.5 Mbps, physical guest pad and approved x360 virtual profile. Compare 720p30 at 3 Mbps. Verify actual Intel hardware encoding/guest decoding, audio and frame pacing. Only launch through verified authorized game route.
5. Complete full match; both players independently control opposite teams, see same score, no stuck inputs. Check disconnect neutralization, focus loss, reconnect, wrong client, host revocation and cold restart/fresh pairing with WAN absent. Record latency, FPS, dropped frames, CPU/GPU/RAM and interface counters. Separate attempted external connections from successful WAN traffic. Do not log PINs or payloads.
6. Test router without WAN, phone hotspot with data off, Windows hotspot, and guest keyboard mapping separately after wired proof. If second PC unavailable, complete all possible single-PC tests and document exact owner steps. Never mark unperformed tests passed. If provenance/backend unresolved, stop that part, continue legitimate networking/capture work.

## 6. Critical controller gate
ViGEmBus is archived/EOL, not production default; trusted already-installed copy only as approved PoC candidate. Paid Virtual HID backend has online licensing restrictions; yearly validation after restart, previously activated lifetime may permit one offline device. Verify exact release docs and distribution rights. No activation/signing bypass, no unsigned driver installation or disabled antivirus. Distinguish preactivated offline gameplay from first-use offline provisioning. Find maintained, signed, documented, distributable controller route; if none, release blocked. XInput polling cannot create virtual pad. Multiple keyboards may merge into one Windows input source; map guest keys to distinct virtual pad rather than forwarding keystrokes. Support adjustable mappings, deadzones/axes, simultaneous controls, release-all, rate limits, stable slots, host approval and error handling. Do not create kernel driver without separate reviewed security, signing and maintenance plan.

## 7. Performance and quality
Research host: Windows 11 x64, i3-1115G4 2c/4t, 11.73 GiB RAM, Intel UHD, 1366x768 display, Intel Quick Sync documented not tested. One sample had ~419 MiB free, remeasure. Game archives split SATA HDD/NVMe through links; preserve layout.
Economy 480p30 1–2 Mbps; balanced 720p30 3 Mbps or 720p60 5 Mbps; high 1080p60 8–12 Mbps only when qualified. Measure game-only and combined CPU/GPU/RAM, encode/decode times, RTT, jitter, loss, frame pacing and real input-to-display. Use at least 30 actions and median/p95 if camera available. Establish and document justified acceptance thresholds before testing. Do not label probe RTT as gameplay latency. 1.5 Mbps video ~675 MB/h local payload, excluding overhead; no internet bundle on physically isolated LAN. Avoid software encoding by default; test hardware path, bounded queues and lower profiles first. Test representative weak hosts/guests, not just owner's PC.

## 8. Phase 2/3 — production companion after gates
Keep .NET 10 WinForms unless evidence supports changing. Separate network/discovery, session/pairing, diagnostics, settings, game detection, streaming adapter and input adapter. Use supported upstream interfaces only. No assumed undocumented CLI/API, no media reinvention until profiling warrants it.
Discovery: subnet-scoped mDNS or UDP, bounded messages, version check, deduplication, expiry, manual IP fallback; announcements untrusted until host-approved pairing. Bind selected LAN interface, check route, fail closed on adapter loss; no silent WAN fallback. Use encrypted authenticated transport from qualified media stack. Guest cannot access desktop controls by default. One approved guest, disconnect/revoke, neutral input on loss. Rate limit, validate messages, avoid arbitrary commands or executable paths from peers, protect local secrets with OS facilities, no telemetry in offline mode.
Host flow: select authorized game, prerequisite checks, select adapter/profile, create private room, approve guest, verify input slots, start through supported mechanism, monitor, end/revoke. Guest: discover/manual IP, select room, pair, test controller, join, reconnect/leave. Guest doesn't need game. Game picker should support known executable names and authorized custom path, read metadata locally, persist preference, no full-disk scanning or upload. Do not launch unknown binaries. Handle no game, missing driver, missing capture, port conflict, wrong network, stale room, pairing refusal, interrupted stream, game exit and clean shutdown.
Settings: controller mapping/test, economy/balanced/high profiles, FPS, audio, selected adapter, reduced motion, accessibility, safe diagnostic export, about and licensing. Network page shows measured values or unavailable; distinguish WAN bytes/local throughput and probe RTT/input-to-photon. No fake rooms or indicators.

## 9. Design direction
Use static design pictures in docs/design and private originals. Dark navy, electric blue accents, compact Windows chrome, white text, thin borders, limited corner radii, green only for verified healthy status. Left navigation: Home, Host Match, Join Match, Game Setup, Controllers, Network Status, Settings, About. Main dashboard: football hero, host/join actions, local network indicator, compatibility status, truthful connection metrics. Host lobby: editable room name, selected adapter, player slots, readiness, pairing request, profile, start/stop. Join: searchable nearby rooms, host name, latency, occupancy, refresh and manual address; empty state and clear unavailable states. Network, controller and setup pages follow same components. Keep layout responsive at 1366x768, test 1024x600 and 125–150% DPI; keyboard navigation, focus, contrast, accessible labels. Use subtle optional animation, no always-running heavy backgrounds, no remote fonts/CDNs. Use original/licensed or generic artwork; mockup club/player branding is illustrative, not a permission to redistribute. Logo: blue shield/gamepad/Wi-Fi identity; vector icon for taskbar and small sizes, detailed generated badge for concept art. Use independent-product disclaimer, no affiliation claim.

## 10. Phase 4 — pilot and packaging
After offline controller gate, qualify clean Windows install/uninstall, staged offline dependencies and pinned verified versions. Build self-contained win-x64 output and then reviewed installer with consent-based driver provisioning; do not claim signed if no trusted signature. Record licenses and notices for every dependency, comply with redistribution terms, provide checksums, rollback and safe uninstall. Keep installers separate from proprietary game files. Build reproducibly in CI, produce artifact and release notes only for verified features. No automatic updates or cloud required offline. Test multiple game patches only with authorized copies. Never claim zero bundles based on mockup.

## 11. Phase 5 — optional later work
Only after LAN stable, evaluate opt-in WAN mode with authentication, explicit bandwidth estimates/limits and no automatic fallback. Tournaments, other local multiplayer games and richer social features later. No native game-server emulation or independent simulation work unless a supported authorized interface and licensing are established.

## 12. Engineering workflow and acceptance
Work in small commits on current development branch or clearly named follow-up branches. Inspect existing PR and CI; do not overwrite work or force push. Add unit tests for protocol validation, timeouts, cancellation, adapter state, discovery expiry, settings and session state; integration tests for loopback and isolated peers; manual test matrix for game/capture/driver/network. Run dotnet build and smoke tests on Windows, review errors and warnings, add CI regression checks. Maintain docs/STATUS.md (date, verified results, pending tests, blockers, commit), docs/TEST-RESULTS.md (versions, machine class, topology, expected/observed, pass/fail/blocked), ADRs for architecture changes and dependency notices. Use VERIFIED/DOCUMENTED/INFERRED/UNKNOWN/NOT TESTED. Store logs locally and publish only sanitized findings. Do not publish original game assets/executables/DLLs/CPKs, save data, credentials, local paths, device identifiers, raw reports or third-party proprietary material. No destructive changes; keep original HDD/SSD layout. Never bypass DRM or security. User approval required for driver/system changes and irreversible operations.

## 13. Your next response/action
Do not merely repeat this specification. Inspect repository and local reports, build/test current branch, fix verifiable defects, record results and begin Phase 1 qualification. If blocked on hardware/approval, give precise steps and advance all independent tasks. Commit and push source/docs/tests to branch, update draft PR. Provide summary of changes, commit URLs, actual tests, failures, outstanding gates, and next command for owner. Do not merge or publish playable release until gates pass.

Primary success: two students, two PCs, one complete football match, no internet bundles. Everything else is secondary.
