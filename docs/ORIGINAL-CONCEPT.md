# Original concept — WolfPlay Connect

Status: **DOCUMENTED** from the material that is in this repository. The ten private Phase 0
reports and the three PNG mockups were not supplied to this session, so this page is a careful
summary, not a verbatim copy of the first documents. Send the ZIP before any design or
research decision that needs the original wording.

## The problem

Two students, two Windows laptops, one football game: PES 2017 on PC, patched to a "FC 26"
build. They play on the same LAN — a home Wi-Fi router with the uplink unplugged, a phone
hotspot with mobile data off, or one Ethernet cable. They have no internet bundles, and the
official PC online service for this game ended years ago. The goal was one complete local
Exhibition match with two independent players, and no internet traffic at all.

## The first name

The first name was **WolfPlay Connect**. It described the owner, not the product, and it was
easy to confuse with the game publisher. It became **PES Connector**: a connector between two
PCs, not a game platform.

The independent-product disclaimer applies to every use of the name and the mark:
"Independent project. Not affiliated with any game publisher."

## Method A — stream the host screen

One PC runs the game. A capture and encode tool sends video and audio over the LAN. The second
PC decodes the stream and sends controller state back. A virtual gamepad on the host makes that
state look like a second, local controller.

- Only the host needs a game copy.
- The game is not modified, so no DRM or anti-cheat is touched.
- The guest needs no game install, only a decoder.
- Cost: the host pays for video encoding; the guest pays for decoding.
- Risk: Windows cannot create a controller from user code. A signed driver is required, and
  that driver is the release gate (ADR-0002).
- Risk: if the stream stalls, both players feel it. Control and video travel on different paths.

## Method B — let the game host the match

Both PCs run the game and the game's own network code carries the match: LAN discovery, direct
IP, or a session service.

- Cheapest CPU and GPU path: no capture, no encode.
- Two full game copies, two full installs, two patch states that must match.
- Blocked: Phase 0 found no supported LAN or direct-IP mode in this build, and the official PC
  online service is closed. A VPN cannot create a session the game does not offer.
- Blocked: two independent simulations of the FOX engine cannot be kept in step without a
  supported interface. Community patches are unqualified and would modify the game.

## Decision

Method A, recorded as architecture C in [AI-HANDOVER.md](AI-HANDOVER.md) §3: one authorized
host runs the existing game, Sunshine captures and encodes, Moonlight decodes and sends pad
state, and an approved signed virtual controller maps that state to the second local player.
The media stack stays outside this application. This app carries the input room, the pairing,
the discovery and the measured values only.

## Hardware limits of the first target

The first target was a Dell Vostro 3400 class laptop: Intel Core i3, 8 GB of RAM, integrated
graphics, 1366×768 display. The research machine reported an i3-1115G4 (2 cores, 4 threads),
about 11.73 GiB of RAM, Intel UHD graphics and a 1366×768 panel.

What that means for Method A:

- **Encoding is the bottleneck.** Software H.264 on two cores cannot hold a smooth 720p60 game.
  Start at 480p30, about 1.5 Mbps, and use the hardware encoder only after it is measured.
- **8 GB is the real floor for a host.** Windows, the game, the capture tool and the encoder
  share it. 4 GB hosts are out of scope for hosting; they can still be guests.
- **The guest is cheaper.** Decoding 480p30 or 720p30 is affordable on integrated graphics.
- **1366×768 limits the window.** The app must stay usable at 1024×600 and at 125–150 % display
  scale, which is why the shell has one column of cards and a scrollbar.
- **The game archives are split across two disks through links.** Do not move or rebuild them.

## What this build does and does not prove

- The input room, PIN pairing, discovery, input validation and host-side arrival timing are
  implemented and verified on one PC only.
- Streaming, the virtual pad and a real two-PC match are **NOT TESTED**. No claim of working
  multiplayer is allowed until two independent players finish a match on an isolated LAN.
