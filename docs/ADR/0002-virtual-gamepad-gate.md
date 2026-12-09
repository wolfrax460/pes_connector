# ADR-0002 — The virtual pad gates guest delivery

Date: 2026-12-09
Status: Open gate, no backend approved for release

## Context

The guest input channel is useless unless the host operating system creates a second,
distinct controller that the game assigns to player 2. XInput can only read pads; it
cannot create one. A driver or a Microsoft-signed transport is required.

Candidates from the Phase 1 review:

| Candidate | Signed | Offline first use | Maintained | Verdict |
| --- | --- | --- | --- | --- |
| ViGEmBus `v1.22.0` | Yes, publisher signed | Plausible, no activation step | Archived, end of life | PoC only |
| LizardByte Virtual HID Driver | Yes | No: online activation, 25-hour revalidation | Yes | Fails the offline gate |
| HIDMaestro `v2.4.2` | Local trust by default; Microsoft-signed USB/IP transport option | Unknown | Yes, MIT | Needs a separate security review |

## Decision

1. Do **not** ship, install or drive any driver from this application yet.
2. Keep the input path backend-neutral: the host validates and counts guest frames and
   exposes one `GamepadState`. The delivery step is a single, small adapter.
3. Treat ViGEmBus as a tested PoC candidate only if the owner approves it on a test PC.
   The app only detects its registered service; it never installs it.
4. Prefer a future adapter that uses a Microsoft-signed transport, so Windows accepts it
   under normal policy and first use needs no internet.
5. Do not write a kernel driver for this project without a separate reviewed plan for
   security, signing and maintenance.

## Consequences

- The room, discovery, pairing, mapping and metrics are complete and verified, but the
  guest pad is not delivered to PES in this build.
- The UI says this in the Host and Controllers pages. It does not show a green
  "ready" state for a path that does not exist.
- A release remains blocked on this gate. Any claim of a working second player is not
  allowed until a signed backend passes a cold, offline install and a full match.
