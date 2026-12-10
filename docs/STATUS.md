# Engineering status — 9 December 2026

Branch `feat/phase-1-lan-companion`, draft PR #1. Baseline at the start of Phase 1: `0125bec`.
Last synced with `origin` at `8498f78`.

## What exists now

- `src/PesConnector.Shared` (net10.0): IPv4 routing rules, diagnostic probe, subnet discovery,
  framed session protocol, TLS + PIN input room, a capped refusal path, normalized gamepad
  state, a pad backend seam, guest keyboard map, host-side arrival timing, settings.
- `src/PesConnector` (net10.0-windows WinForms): eight-page dark-navy shell from the design
  references, game inspection, prerequisite detection, XInput read, opt-in key capture,
  sanitized diagnostics export, UI smoke with accessibility and layout checks, self-check.
- `src/PesConnector/Cli`: headless `--host` and `--guest` modes. Steps:
  [HEADLESS-TESTING.md](HEADLESS-TESTING.md).
- `tests/PesConnector.Tests`: 27 default regression checks plus one opt-in live discovery check.
- `build/publish.ps1` and `build/pes-connector.iss`: self-contained staging folder and a reviewed
  installer definition.

## Verified on this PC (2026-12-09, Africa/Kigali)

| Item | Result | Evidence |
| --- | --- | --- |
| .NET SDK | **PASS** | SDK `10.0.401` and `10.0.102`, runtime `10.0.12` |
| GitHub Actions run `48304128709` on `d57ba14` | **PASS** | build, 25 checks, self-check, publish and artifact upload passed |
| Release build, all projects, `--warnaserror` | **PASS** | 0 warnings, 0 errors |
| Regression suite | **PASS** | 27 checks, 0 failed on the merged branch (`67191f6`); CI run `48304128709` on `d57ba14` passed 25 |
| Busy-path handshake cap | **PASS** | 12 peers while busy: peak 2 handshakes, extras closed at accept, paired guest kept sending |
| Pad backend seam | **PASS** | null backend by default (`IsAvailable` false); a test backend received frames and one neutral frame on leave; 0 backend failures |
| Input arrival interval on Host and Network pages | **PASS** | both pages carry the label; short windows read "Not measured" |
| Accessibility report (names, tab stops) | **PASS** | 0 problems on all eight pages, rechecked after the join-flow change |
| Layout check, 1200×720 and 1024×600 | **PASS** | 0 clipping problems at 100 % |
| Layout check at 125 % and 150 % (simulated scale) | **PASS** | 0 problems; fonts and sizes scaled inside the same window |
| Text contrast | **PASS** | measured; one defect fixed (primary button 3.76:1 → 5.24:1) |
| Loopback TLS room pairing with PIN | **PASS** | pair, input delivered, neutral frame on disconnect |
| Headless host and guest, two processes | **PASS** | fixed PIN, frames cross, wrong PIN refused, neutral after leave |
| Self-contained win-x64 publish | **PASS** | 224 files in `artifacts/win-x64`; bundled runtime runs `--self-check` and pairs headless |
| Installer compilation | **BLOCKED** | Inno Setup 6 is not installed; needs owner approval |
| Two-PC match | **NOT TESTED** | no second PC in this session |
| Sunshine/Moonlight streaming | **NOT TESTED** | not installed here |
| Virtual pad delivery to PES | **BLOCKED** | seam exists, no approved signed backend |
| Physical pad input | **NOT TESTED** | no controller connected (`--self-check`: no slots) |
| Real 125 % / 150 % display | **NOT TESTED** | only the simulated scale check above |
| Taskbar and installer icon | **NOT DONE** | no `.ico` committed; `SetupIconFile` not set |

## Blockers and open gates

1. **Controller gate.** ViGEmBus is archived; the signed LizardByte Virtual HID Driver needs
   online activation. The room now delivers guest state to one `IPadBackend`; the shipped
   implementation is `NullPadBackend`, so nothing reaches the game. See
   [ADR-0002](ADR/0002-virtual-gamepad-gate.md).
2. **Authorized launch path.** Only a modded copy with unknown provenance was available
   earlier. No session may be presented as a match until both players use authorized copies.
3. **Two independent players.** Not performed. Nothing in this repository claims multiplayer
   works.
4. **Installer and signature.** The definition exists; compilation and signing need the owner.

## Inputs not available in this session

The private ZIP with the ten Phase 0 reports, the three PNG concept images and the generated
logo was not supplied. [ORIGINAL-CONCEPT.md](ORIGINAL-CONCEPT.md) is a summary from this
repository, not a copy of the original reports.

## Next commands for the owner

```powershell
dotnet build src/PesConnector/PesConnector.csproj -c Release --warnaserror
dotnet run --project tests/PesConnector.Tests/PesConnector.Tests.csproj -c Release
src\PesConnector\bin\Release\net10.0-windows\PesConnector.exe --ui-smoke
src\PesConnector\bin\Release\net10.0-windows\PesConnector.exe --self-check
powershell -File build/publish.ps1
```

`pwsh` is PowerShell 7 and is not needed: Windows PowerShell 5.1 runs `build/publish.ps1`.

Then follow [QUICKSTART.md](QUICKSTART.md) for the isolated two-PC test, and record the result
in [TEST-RESULTS.md](TEST-RESULTS.md).

## Update 2026-12-10

- **First real two-PC pairing: VERIFIED by the owner (not by CI).** Host and guest paired on a Windows
  phone hotspot (`192.168.137.x`): the host page showed "Paired. Guest controls input slot 1", and the
  guest saw the room in Nearby rooms. The school network (`10.5.x.x`) did not work: `ping` returned
  "Destination host unreachable" from the guest's own address, which points to client isolation.
  This proves discovery and pairing only. It does not prove a match, video or gameplay input.
- Join flow now accepts `ip` or `ip:port` and PINs pasted with spaces or hyphens; errors say what to check.
- Match checklist added to Host and Join pages (`MatchGuide`). CI run `48499802884`: 28 checks pass.
- Decision: use the official Sunshine and Moonlight unchanged. See [ADR-0004](ADR/0004-bundle-official-streaming-stack.md).
- The checklist and join-flow screens were checked by CI build and tests only. Nobody has looked at the
  new checklist on a real window yet.

### Next for the next agent

1. Owner: install official Sunshine on the host and Moonlight on the guest, record versions and the
   result of pairing them over the hotspot in `TEST-RESULTS.md`.
2. Read `moonlight --help` from the installed release on a test PC. Only then consider a launcher.
3. Gamepad backend stays blocked until the owner approves a test (ADR-0002).
