# Third-party notices

PES Connector source is MIT licensed. See `LICENSE`.

## Bundled with the app

| Component | Version | License | Notes |
| --- | --- | --- | --- |
| .NET runtime and Windows Desktop runtime | 10.0.x | MIT | Included in the self-contained win-x64 publish only. |
| .NET libraries (`System.*`, `Microsoft.Win32.*`) | 10.0.x | MIT | Part of the runtime pack. |

The app uses only in-box .NET libraries. It adds no NuGet package.

## Detected but not bundled, installed or driven

| Component | Reviewed release | License | Use in this build |
| --- | --- | --- | --- |
| Sunshine | `v2026.914.233613` | GPL-3.0 | Detected only. The owner installs it separately. |
| Moonlight PC | `v6.2.0` | GPL-3.0 | Detected only. The owner installs it separately. |
| Nefarius ViGEmBus | `v1.22.0` | BSD-3-Clause | Registered service is detected. Archived upstream. Not driven by this build. |
| LizardByte Virtual HID Driver | `v2026.914.1218.10` | See upstream | Not detected or used. Needs online activation. |
| HIDMaestro | `v2.4.2` | MIT | Reviewed only. Not used. |

## Not included

No game executable, archive, patch, data pack, save file, driver package, installer
binary, PIN, key capture or research report from the private bundle is in this
repository or in the published output.
