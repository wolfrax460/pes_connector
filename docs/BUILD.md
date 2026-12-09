# Build and run

Needs Windows 10 21H2 or later (Windows 11 recommended) and the .NET 10 SDK.
No NuGet package is used, so a restore works from the SDK alone.

## Projects

| Path | Target | Purpose |
| --- | --- | --- |
| `src/PesConnector.Shared` | net10.0 | Networking, discovery, session, input, settings |
| `src/PesConnector` | net10.0-windows | WinForms app |
| `tests/PesConnector.Tests` | net10.0 | Regression suite, loopback only |

## Build and test

```powershell
dotnet --list-sdks
dotnet build src/PesConnector/PesConnector.csproj -c Release --warnaserror
dotnet run --project tests/PesConnector.Tests/PesConnector.Tests.csproj -c Release
```

Optional live subnet discovery check (uses the first eligible adapter; firewall may ask):

```powershell
$env:PESC_LIVE_DISCOVERY = '1'
dotnet run --project tests/PesConnector.Tests/PesConnector.Tests.csproj -c Release
```

## Run the app

```powershell
dotnet run --project src/PesConnector/PesConnector.csproj -c Release
```

Command-line modes:

| Mode | Purpose |
| --- | --- |
| `--self-check` | Print adapters, prerequisites, game metadata and pad slots; write `%LOCALAPPDATA%\PesConnector\self-check.txt` |
| `--ui-smoke` | Build the shell, show it briefly, close it; exit code 0 means no exception |
| `--ui-smoke --shot <file.png>` | Also save one screenshot |
| `--ui-smoke --shot-dir <folder>` | Save one PNG per page |
| `--ui-smoke --size 1024x600` | Set the client size for a layout check |
| `--layout-report` | Print measured card sizes and child bounds for layout work |
| `--host --pin 123456` | Headless host; prints room id, PIN, fingerprint and input counters |
| `--guest --host <ip> --pin 123456` | Headless guest; pairs and sends a synthetic pad pattern |
| `--help` | Print the headless usage |

Headless pairing steps and expected output: [HEADLESS-TESTING.md](HEADLESS-TESTING.md).

## Publish a portable folder

```powershell
powershell -File build/publish.ps1
```

`pwsh` (PowerShell 7) is optional; Windows PowerShell 5.1 runs the same script.

This writes `artifacts/win-x64` (self-contained, about 224 files), copies the license,
quick start, headless guide and notices, and writes `SHA256SUMS.txt`. Test it with:

```powershell
artifacts\win-x64\PesConnector.exe --self-check
```

The publish is **not** signed. Do not describe it as signed.

## Installer (optional, needs Inno Setup 6)

```powershell
powershell -File build/publish.ps1
ISCC.exe build\pes-connector.iss
```

Output goes to `build\output`. The definition installs with user privileges, adds no
driver, no firewall rule and no certificate, and removes only
`%LOCALAPPDATA%\PESConnector` on uninstall. Compilation and signing need the owner's
approval; see [STATUS.md](STATUS.md).

## Ports on the test LAN

| Port | Use |
| --- | --- |
| 42717/TCP | Diagnostic probe |
| 42718/TCP | Input room |
| 42719/UDP | Discovery broadcast |

Allow the app on the private network profile for the test interface only. Do not forward
these ports and do not enable UPnP.

## Troubleshooting

| Symptom | Likely cause |
| --- | --- |
| Room does not open | Port 42718 already in use, or the adapter was removed. Choose another adapter. |
| Guest list stays empty | Firewall blocks UDP 42719, or the PCs are on different subnets. Use the manual address. |
| "No direct route" from the probe | A gateway or a second adapter owns the route. Use one test link. |
| Pairing refused | Wrong PIN, room closed, or three earlier failures blocked the address for ten minutes. |
| Keyboard input does nothing in the game | Expected: no approved signed virtual pad backend is wired yet. |
