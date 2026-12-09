# Two-PC test — operator steps

Follow this in order. Do not skip the isolation checks. Stop and write the result in
[TEST-RESULTS.md](TEST-RESULTS.md) even if the test fails.

Status of this build: the local room, discovery and input channel are verified on one
PC. A two-PC match with the game is **not** verified.

## 0. What you need

- Two Windows 11 PCs (or Windows 10 21H2+), 4–8 GB RAM each.
- One authorized PES 2017 installation on the host only. Do not use an unverified copy.
- An Ethernet cable, a small switch, a router with the uplink unplugged, or a phone
  hotspot with mobile data off.
- A physical controller for each player, or a keyboard for the guest.

## 1. Isolate the network

1. Connect the two PCs directly, through a switch, or to the hotspot.
2. On a router, remove the WAN cable. On a phone, turn mobile data off.
3. Give both PCs addresses in one private subnet if there is no DHCP (for example
   `192.168.50.2/24` and `192.168.50.3/24`) with no default gateway.
4. Check `ipconfig` on both PCs and confirm there is no other uplink that carries traffic.
   A private address alone does not prove isolation.
5. Keep Windows Firewall on. If the room is unreachable, allow the app on the private
   profile **for the test interface only**. Ask the owner before any firewall change.

## 2. Prepare each PC

1. Copy `PesConnector.exe` and its folder from `artifacts/win-x64` to each PC, or run the
   installer when one exists. No .NET install is needed for the self-contained folder.
2. Run `PesConnector.exe --self-check` and keep the printed report.
3. Install Sunshine on the host and Moonlight on the guest from their official releases.
   This app does not install them.

## 2b. Optional: headless pairing check

Before you start the game, you can check the pair with no window. On the host PC run
`PesConnector.exe --host --pin 123456`, then on the guest PC run
`PesConnector.exe --guest --host <host ip> --pin 123456`. The host must show rising frame
counters. Full steps: [HEADLESS-TESTING.md](HEADLESS-TESTING.md). This checks pairing
and input transport only. It is not a match.

## 3. Host

1. Open **Game setup**, select your authorized game executable, then **Re-inspect**.
   Metadata is read only. The app never launches the game.
2. Open **Host match**, choose the LAN adapter, set a room name and open the room.
3. Read the PIN and fingerprint aloud to the other player. Never put them in a shared
   chat or a screenshot.
4. Watch **Network status** while the guest pairs. Frames received and dropped are real
   counters. A wrong PIN, a blocked address and a second guest appear as refusals.

## 4. Guest

1. Open **Join match**. Wait for the room to appear, or type the host address.
2. Select the room, enter the PIN, then **Pair with room**.
3. Compare the fingerprint shown on both screens.
4. Tick **Send guest keyboard as player 2 pad** only when you want the keyboard mapped to
   the guest pad. The mapping is on the **Controllers** page.
5. In Moonlight, pair with the host PIN flow, use the manual host address, disable remote
   desktop keyboard and mouse, and start the Economy profile (480p30, about 1.5 Mbps).

## 5. Match

1. In the game, start an Exhibition match and confirm two separate controls work.
2. Complete a full match. Note the score on both PCs.
3. Test at least 30 alternating actions and 10 simultaneous actions.
4. Disconnect the guest once. The host must drop to neutral input, not a stuck control.
5. Reconnect and finish. Leave the room and confirm the host returns to waiting.

## 6. Record

Write into [TEST-RESULTS.md](TEST-RESULTS.md):

- Date, time, place.
- PC models, RAM, GPU, Windows build.
- Topology and how WAN was removed.
- Release and versions of Sunshine and Moonlight.
- PIN pairing result, refusals, neutral-on-disconnect result.
- Score seen on both PCs.
- Control RTT from the app, frame drops, adapter bytes.
- Frame rate from Moonlight diagnostics.
- Anything that failed, with the exact message.

Use **Settings → Export diagnostics** for a masked local report. Do not publish raw
screenshots that show the PIN or personal file paths.
