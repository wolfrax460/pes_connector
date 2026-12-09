# ADR-0001 — Private input room over TLS with a PIN proof

Date: 2026-12-09
Status: Accepted for Phase 1

## Context

The guest must control the second player without a second game copy. Video and audio come
from Sunshine and Moonlight, which already forward their own gamepad stream. Guest
**keyboard** input cannot go through Moonlight as keyboard, because Windows merges
keyboards into one input source. The guest keyboard must therefore arrive as a separate,
identifiable gamepad state.

That needs a small authenticated channel between the two PCs on a LAN with no
internet, account, relay or external service.

## Decision

Add a companion channel on TCP port 42718:

- TLS 1.2 or 1.3 with an ephemeral self-signed certificate created for each room.
- The certificate is never installed or trusted by Windows.
- A discovered guest pins the fingerprint (first 8 bytes of the certificate SHA-256).
  A manual guest relies on the PIN and a spoken fingerprint comparison.
- Pairing uses `PBKDF2-HMAC-SHA256(pin, nonce, 60000)` over a fresh 32-byte nonce.
- Three failed attempts from one address block that address for ten minutes.
- One guest per room. A second guest is refused.
- Frames are versioned, typed and length bounded (512-byte payload cap).
- Input rate is capped at 240 frames per second. The newest sequence number wins.
- A neutral state is raised on every disconnect, timeout or error.
- The channel carries controller state only. It cannot run commands, open paths or read
  files.

## Alternatives considered

| Option | Why not chosen |
| --- | --- |
| Plain TCP with a shared token | No confidentiality or integrity on Wi-Fi. |
| Named pipes or Windows IPC | Works on one PC only. |
| Relay or cloud pairing server | Violates the offline, no-account requirement. |
| Put keyboard mapping inside Sunshine | Upstream Sunshine cannot map a second keyboard to a distinct pad. |
| Wait for game LAN support | No supported LAN mode was established for the target patch. |

## Consequences

- A working offline pair needs no internet, account or certificate authority.
- The 6-digit PIN is weak on its own; rate limiting is the compensating control. A release
  build should use a longer code or require the fingerprint comparison.
- Discovery announcements are unauthenticated; pairing still requires the PIN.
- The host must distribute PIN and fingerprint out of band.
- The app now owns a small protocol. It must keep the frame and proof limits, or a hostile
  peer could cause extra work.
