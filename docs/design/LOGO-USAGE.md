# Logo usage

Status: **DOCUMENTED**. The rules below are binding for every build, document and store page.

## What the mark is

A blue shield with a gamepad and two Wi-Fi arcs: two laptops joined by a pad and a local
signal. It is original artwork for this project. It does not copy a publisher mark.

Two forms exist:

| Form | File | Use |
| --- | --- | --- |
| Detailed generated badge (PNG) | owner's private ZIP, **not in this repository** | concept art, large promotional images only |
| Simplified vector mark | `docs/design/logo.svg`, drawn in code by `src/PesConnector/Ui/LogoMark.cs` | app header, taskbar, window icon, installer, documentation |

## Size rules

The detailed badge has thin lines and small dots. Below roughly 64 px they turn to mud. Use the
vector mark from 16 px to 64 px, and use the simplified drawing (`LogoMark.Draw(..., detailed:
false)`) below 48 px, where the gamepad cross and dots are dropped.

| Size | Form | Notes |
| --- | --- | --- |
| 16–32 px | simplified vector | taskbar, tray, list icons |
| 33–64 px | vector with the pad mark | window title bar, installer |
| 65–256 px | full vector | app header, documentation |
| above 256 px | detailed badge, only if the owner supplies it | promotional use, not shipped |

## Clear space and background

- Keep clear space of at least 12 % of the mark width on every side.
- Use the mark on `#081525` or `#10243A`. Do not place it on white, on a photograph, or on a
  club colour.
- Do not redraw, recolour, stretch, rotate or add effects. The gradient is part of the mark.
- Do not put a football club crest, a player image, or a publisher logo near the mark.

## Disclaimer

Every public use — README, About page, installer, release notes, store page — shows:

> Independent project. Not affiliated with any game publisher.

The About page already carries this line. Do not shorten it to "unofficial" alone.

## Forbidden marks

Do not use the PES, Konami, EA, FIFA, FC or any club or league logo, badge, wordmark or kit.
Do not use a screenshot of the game as a logo. The mark never implies endorsement.

## Current gaps

- No `.ico` file is committed, and `build/pes-connector.iss` has no `SetupIconFile` entry yet.
  Taskbar and installer icon work needs a committed vector-derived `.ico` at 16, 32, 48, 64,
  128 and 256 px, produced from `logo.svg`. Until then, the app uses the drawn mark in its
  header only.
- The private PNG badge was not supplied, so its exact colours were never compared with the
  vector mark. The vector mark follows the palette in `docs/design/README.md`.
