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

The TCP probe listens on a selected private or link-local IPv4 address on port 42717. Join accepts a dotted-decimal IPv4 address and requires a direct Windows route on an eligible interface. The probe sends or answers a fixed diagnostic message. Use this unauthenticated test on an isolated, trusted LAN. Confirm WAN isolation separately, especially with virtual adapters or alternate network paths. Stop the listener when done.

The game picker offers `PES2017.exe` and `FC 2026.exe` in its default filter and shows the selected basename with compatibility marked unverified. Picking a file does not launch it.

See the [local validation report](LOCAL-VALIDATION.md) and the [two-PC experiment](PHASE-1.md).
