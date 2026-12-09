# Engineering status — 9 December 2026

Branch `feat/phase-1-lan-companion`. Baseline at the start of this work: `0125bec`.
Earlier validated state: `a586271` (diagnostic probe only).

## What exists now

The prototype grew into a functional **offline host-and-join companion**:

- `src/PesConnector.Shared` (net10.0): IPv4 routing rules, diagnostic probe, subnet
  discovery, framed session protocol, TLS + PIN input room, normalized gamepad state,
  guest keyboard map, settings.
- `src/PesConnector` (net10.0-windows WinForms): eight-page dark-navy shell from the
  design references, game inspection, prerequisite detection, XInput read, opt-in key
  capture, sanitized diagnostics export, UI smoke and self-check modes.
- `src/PesConnector/Cli`: headless `--host` and `--guest` modes. They pair two PCs over
  the real input room and print frame counters, with no window and no video. Steps:
  [HEADLESS-TESTING.md](HEADLESS-TESTING.md).
- `tests/PesConnector.Tests`: 23 default regression checks plus one opt-in live
  discovery check. CI run `48299889458` passes all 23.
- `build/publish.ps1` and `build/pes-connector.iss`: self-contained staging folder and a
  reviewed installer definition.

## Verified on this PC (2026-12-09, Africa/Kigali)

| Item | Result | Evidence |
| --- | --- | --- |
| .NET SDK | **PASS** | SDK `10.0.401` and `10.0.102`, runtime `10.0.12` |
| Release build, shared + app + tests | **PASS** | zero warnings, zero errors |
| Regression suite | **PASS** | 23 checks, 0 failed (CI `48299889458`) |
| Live subnet discovery broadcast | **PASS** | 22 checks with `PESC_LIVE_DISCOVERY=1`; room found on `192.168.56.1` |
| Loopback TLS room pairing with PIN | **PASS** | pair, input delivered, neutral frame on disconnect |
| Headless host and guest, two processes | **PASS** | fixed PIN, 214 frames, 0 dropped, wrong PIN refused, neutral after leave |
| Wrong PIN, repeated failures, busy room, fingerprint mismatch | **PASS** | all refused as designed |
| UI smoke, 1200×720 and 1024×600 | **PASS** | form builds, eight pages render, no unhandled exception |
| Self-contained win-x64 publish | **PASS** | 224 files in `artifacts/win-x64`, bundled runtime runs `--self-check` and pairs headless |
| Installer compilation | **BLOCKED** | Inno Setup 6 is not installed; needs owner approval |
| Two-PC match | **NOT TESTED** | no second PC in this session |
| Sunshine/Moonlight streaming | **NOT TESTED** | not installed here |
| Virtual pad delivery to PES | **BLOCKED** | no approved signed backend wired |
| Physical pad input | **NOT TESTED** | no controller connected (`--self-check`: no slots) |
| 125 % / 150 % DPI | **NOT TESTED** | one DPI scale only |

## Blockers and open gates

1. **Controller gate.** ViGEmBus is archived; the signed LizardByte Virtual HID Driver
   needs online activation. No approved backend writes the guest slot, so guest input is
   validated and counted but not delivered to the game. See
   [ADR-0002](ADR/0002-virtual-gamepad-gate.md).
2. **Authorized launch path.** Only a modded copy with unknown provenance was available
   earlier. No session may be presented as a match until both players use authorized
   copies.
3. **Two independent players.** Not performed. Nothing in this repository claims
   multiplayer works.
4. **Installer and signature.** The definition exists; compilation and signing need the
   owner.

## Inputs not available in this session

The private ZIP with the ten Phase 0 reports, the three PNG concept images and the
generated logo was not supplied, so the work used `docs/RESEARCH-SUMMARY.md`, the earlier
reports already quoted in the repository, and the four design vectors in `docs/design`.
Send the ZIP before any design or research decision that needs the original images.

## Next commands for the owner

```powershell
dotnet build src/PesConnector/PesConnector.csproj -c Release --warnaserror
dotnet run --project tests/PesConnector.Tests/PesConnector.Tests.csproj -c Release
src\PesConnector\bin\Release\net10.0-windows\PesConnector.exe --self-check
powershell -File build/publish.ps1
```

`pwsh` is PowerShell 7 and is not needed: Windows PowerShell 5.1 runs
`build/publish.ps1` in the same way.

Then follow [QUICKSTART.md](QUICKSTART.md) for the isolated two-PC test, and record the
result in [TEST-RESULTS.md](TEST-RESULTS.md).
