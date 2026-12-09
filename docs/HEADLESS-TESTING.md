# Headless pairing test — two PCs, no window

`PesConnector.exe` has two console modes. They use the real input-room code: TLS, the
room PIN, the pinned certificate fingerprint and the framed input channel. They carry no
video. They do not write input into the game.

Use them to check discovery, the PIN, the firewall and input frames before you start the
game, Sunshine or Moonlight. Keep the printed log for [TEST-RESULTS.md](TEST-RESULTS.md).

## 1. Host PC

Open PowerShell in the folder that holds `PesConnector.exe`:

```powershell
.\PesConnector.exe --host --pin 123456
```

Add options only when you need them:

| Option | Meaning |
| --- | --- |
| `--adapter 192.168.50.2` | Use this local address. Without it the app takes the first private adapter. |
| `--port 42718` | Room port. The default is 42718. |
| `--room "Kitchen cup"` | Room name that other PCs see in discovery. |
| `--name "Owner PC"` | Host name that other PCs see. |
| `--pin 123456` | Fixed PIN for a scripted test. Without it the PIN is random. |
| `--no-discovery` | Do not broadcast on UDP 42719. |
| `--seconds 30` | Stop after 30 seconds. Zero or no option means run until Ctrl+C. |

The host prints:

```
14:04:40 ROOM id=779DC599 pin=123456 fingerprint=6F9B460F2502098B
14:04:40 LISTEN address=127.0.0.1:43319 adapter="Loopback" discovery=off
14:04:47 EVENT state=Connected status="Paired with Guest PC." guest=Guest PC
14:04:48 STATUS state=Connected guest=Guest PC frames=36 dropped=0 last="LX 19563 LY -19563 ..."
```

Read the PIN and `address=...` to the other player. Do not put them in a shared chat.

## 2. Guest PC

```powershell
.\PesConnector.exe --guest --host 192.168.50.2 --pin 123456
```

| Option | Meaning |
| --- | --- |
| `--host 192.168.50.2[:42718]` | Host address, with an optional port. Required. |
| `--pin 123456` | The PIN the host shows. Required. |
| `--name "Guest PC"` | Name the host shows for you. |
| `--room 779DC599` | Join one room id. Without it the PIN alone authenticates the pair. |
| `--fingerprint 6F9B460F2502098B` | Pin the host certificate from discovery. Optional. |
| `--seconds 30` | Stop after 30 seconds. Zero or no option means run until Ctrl+C. |

The guest sends a synthetic pad pattern: a tap on A, a d-pad up pulse and a moving left
stick. The guest prints:

```
14:04:47 PAIRED host=127.0.0.1:43319 slot=1 fingerprint=6F9B460F2502098B pinned=False
14:04:50 STATUS frames=107 dropped=0 rtt=15.0 ms connected=True
14:04:53 SUMMARY paired=true framesSent=214 dropped=0 rttMs=0.0 seconds=6 connected=True
```

The host must show the same frame count and a moving stick. If the guest pairs but the
host shows `frames=0`, the input path is broken; stop and record it.

## 3. Read the result

| Signal | Meaning |
| --- | --- |
| Exit code 0 | Paired and input arrived (host) or was sent (guest). |
| Exit code 1 | No pair, or no input frames. Read the `PAIR failed:` line. |
| Exit code 2 | Wrong arguments. The app prints the usage. |
| `PAIR failed: Wrong room PIN.` | The PIN does not match. |
| `PAIR failed: The host already has a guest.` | One guest is already paired. |
| `PAIR failed: The host certificate does not match the discovered room.` | The fingerprint changed. Close the room and start again. |
| `DISCONNECTED the host closed the session.` | The host stopped or the link dropped. |

## 4. Firewall

Keep Windows Firewall on. If discovery does not work but the manual address does, allow
`PesConnector.exe` on the **Private** profile for the test interface only. The room needs
TCP 42718. Discovery needs UDP 42719.

## Limits

- Loopback hides switch, cable and firewall faults. Run the test on the two real PCs.
- The pattern is synthetic. It does not prove that a physical pad or the guest keyboard
  reaches the game: no signed pad backend is wired yet (see
  [ADR-0002](ADR/0002-virtual-gamepad-gate.md)).
- This test proves pairing and input transport only. It is not a match, and it does not
  prove streaming or gameplay latency.
