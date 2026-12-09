# Build the diagnostic prototype

Requires Windows 11 or a supported Windows version for .NET 10, and the .NET 10 SDK. The WinForms shell is a preliminary native UI, not the final design.

From the repository root:

```powershell
dotnet build src/PesConnector/PesConnector.csproj -c Release
dotnet run --project tests/LanProbe.Tests/LanProbe.Tests.csproj -c Release
dotnet run --project src/PesConnector/PesConnector.csproj
```

An optional self-contained x64 build for staging on a second PC (restore may require internet on the build machine):

```powershell
dotnet publish src/PesConnector/PesConnector.csproj -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

Transfer the entire output directory to the second PC. No installer, game files, drivers, telemetry, or streaming engine are included. A self-contained build is not a signed installer.

The TCP probe listens on a user-selected private IPv4 interface, port 42717, and responds only to a fixed diagnostic request. It does not grant input access or launch games. It is unauthenticated, so use only on an isolated trusted LAN. Private addressing alone cannot establish that routing stays on a physical LAN; confirm WAN isolation separately. Do not expose the port to the Internet. Stop the listener when not in use. The game file picker only displays a selected filename; it does not verify compatibility or persist the path.

See [Phase 1](PHASE-1.md) for the actual gameplay experiment and acceptance gates.
