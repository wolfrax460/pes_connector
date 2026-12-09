# PES Connector

An independent Windows companion for playing authorized PES 2017 local Exhibition
matches across two computers on an isolated LAN. Intended to support FC 26 patches where
compatible. Not affiliated with Konami or EA.

**Phase 1 build: local room, discovery and input channel are verified on one PC. A
two-computer match is not proven yet.**

## What this build does

- Finds eligible IPv4 adapters and keeps traffic on a direct local route.
- Announces a room on the local subnet (UDP 42719) and lists nearby rooms.
- Opens one private input room (TCP 42718) with TLS, a per-room certificate, a PIN,
  fingerprint pinning and rate-limited pairing.
- Carries validated controller state from the guest and counts real frames, drops and a
  control round trip.
- Maps the guest keyboard to a separate pad state, with an opt-in capture of bound keys
  only.
- Inspects the game executable read-only and detects Sunshine, Moonlight and a controller
  service without installing anything.
- Runs a fixed TCP diagnostic probe (42717) to check reachability on the test link.
- Saves settings locally, exports masked diagnostics, and shows measured values only.

## What it does not do

- No video capture or encoding. Use an approved Sunshine and Moonlight install.
- No game launch, patch, DRM or driver signing bypass.
- No virtual pad delivery yet: no approved signed backend is wired, so guest input does
  not reach PES. See [ADR-0002](docs/ADR/0002-virtual-gamepad-gate.md).
- No internet, account, cloud, relay or telemetry.

## Start here

- [Two-PC operator steps](docs/QUICKSTART.md)
- [Build and run](docs/BUILD.md)
- [Current status](docs/STATUS.md) and [test results](docs/TEST-RESULTS.md)
- [Architecture](docs/ARCHITECTURE.md) and [decision records](docs/ADR)
- [Controller backend review](docs/CONTROLLER-BACKEND.md)
- [Engineering handover](docs/AI-HANDOVER.md) and [agent continuation](docs/AI-HANDOVER-NEXT.md)
- [Design references](docs/design/README.md)

Source is MIT licensed; external components keep their own licenses. No proprietary game
files or third-party binaries are included.
