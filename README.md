# PES Connector

An independent Windows companion project for playing authorized PES 2017 local exhibition matches across two computers on an isolated LAN. Intended to support FC 26 patches where compatible. Not affiliated with Konami or EA.

**Phase 1: diagnostic prototype, not playable multiplayer yet.**

The current WinForms shell can select a local IPv4 adapter, start a TCP diagnostic listener, check a host's reachability, measure probe round-trip time, and display a manually selected game executable name. It does not stream, forward controls, discover rooms automatically, or verify game compatibility. It has no cloud backend or telemetry.

- [Build and run](docs/BUILD.md)
- [Single-PC validation results](docs/LOCAL-VALIDATION.md)
- [Two-PC experiment and release gates](docs/PHASE-1.md)
- [Windows controller backend review](docs/CONTROLLER-BACKEND.md)

The planned media architecture uses separately installed Sunshine and Moonlight with an approved virtual gamepad backend, subject to real two-PC testing and licensing review. Native LAN support has not been established for the target patch. No proprietary game files or third-party binaries are included.

Original project source is MIT licensed; external components have their own licenses.

## Agent handover

Start with [AI engineering handover](docs/AI-HANDOVER.md), [research summary](docs/RESEARCH-SUMMARY.md), [current status](docs/STATUS.md), and [visual references and logo](docs/design/README.md). The owner can provide the original PNG concept art and private research bundle separately.
