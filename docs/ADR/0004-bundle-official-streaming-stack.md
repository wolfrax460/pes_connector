# ADR-0004 — Use the official Sunshine and Moonlight unchanged (option A)

Date: 2026-12-10
Status: Accepted by the owner for now; revisit after the first real match

## Context

PES Connector carries input and pairing only. Video and audio need a capture, encode, network
and decode stack. The first two-PC pairing worked on 2026-12-09 over a phone hotspot (the school
network blocked laptop-to-laptop traffic). The owner asked whether to copy Sunshine and Moonlight
into the app to be independent.

## Options

| Option | Summary | Effort | Licence effect |
| --- | --- | --- | --- |
| A | Install the official Sunshine and Moonlight as separate programs. The app checks, guides and later may start them. | Moderate | None for our MIT code; ship their licences and source links |
| B | Fork and rebrand their code. | High | Our fork must follow their GPL-3.0 terms |
| C | Write our own capture, encode, transport and decode. | Very high | None, but latency on weak PCs is a hard problem |

## Decision

Use **A**. Keep the media stack external and unmodified. Revisit C only with measurements that
show the official stack cannot meet the weak-PC targets.

## Consequences

- The app shows a match checklist (Host and Join pages). A step is "Done" only when the app saw it.
  Setting up Sunshine, pairing Moonlight and starting the game are "Do in another app".
- No launcher is built yet. Moonlight's command line is not documented in its README or wiki, and this
  project does not assume undocumented interfaces. Before adding a launcher, find an official document
  or read the release's own `--help` on a test PC and record the result here.
- Sunshine's application list is configured in its own web page. The documented fields include
  `name`, `cmd`, `detached`, `prep-cmd`, and `image-path`.
- The Player 2 gamepad is still blocked by ADR-0002. Option A does not remove that gate.
- The installer, when built, must ship both licences (GPL-3.0) and a source link, keep the programs
  unmodified, and still obtain consent before any driver step.
