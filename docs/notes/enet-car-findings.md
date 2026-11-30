# ENET car findings (plan 01, Task 8)

Our own traffic only. VIN masked as `WBA…last4`, MAC partly masked. Everything sent was read-only:
the HSFZ identification request, `22 F190` and `19 02`.

## F36, macOS, 2026-11-30

Setup: MacBook, USB-Ethernet adapter "USB 10/100/1000 LAN" (`en8`), ENET cable, ignition on, engine off.
Wi-Fi was on (phone hotspot, `en0`, 172.20.10.x) for the whole session.

| Check | Result |
|---|---|
| Link-local address | `en8` got `169.254.155.68` about 8 s after the link came up, and about 1 s after the car woke again. |
| Protocol | **HSFZ**: UDP 6811 discovery, TCP 6801 diagnostics. DoIP was not needed. |
| Announcement | 56-byte UDP datagram = 6-byte header (length `0x32` = 50, control `0x0011`) + ASCII `DIAGADR10BMWMAC001A37……BMWVINWBA…3335`. No padding or terminator. |
| Gateway address | **`0x10`**. `DIAGADR10` is **hex**: the VIN answers at `0x10`, and `0x0A` is rejected with `0x0043`. |
| Tester address `0xF4` | Accepted. |
| Control words seen | `0x0002` (ack, one per request), `0x0001` (answers), `0x0043` (unknown address). No `0x0012` alive checks. |
| Idle 60 s on one session | No frames from the gateway. The VIN read worked before and after, so no keep-alive is needed. |
| Other device on the cable | `169.254.152.236`, MAC `00:13:1E:…`: answers ARP, not ping, refuses TCP 6801. **Not the gateway** (also seen by BmwCoder). Don't treat the first ARP neighbour as the car. |
| Local-network prompt (macOS) | None appeared. |
| Gateway refuses TCP, still answers discovery | Seen once after the car had sat with the engine off: discovery answered, TCP 6801 connect failed. Switching the ignition on again fixed it (BmwCoder saw the same). |
| Car sleep | The link went down (`en8` `inactive`) while the car was left with the ignition off. It came back after the ignition was switched on again. |

### Bugs found and fixed (test-first)

1. **`DIAGADR` parsed as decimal.** `DIAGADR10` became `0x0A`, so `diag vin` after discovery asked the wrong
   address. Fix: read at most 2 hex digits, and stop before the next `BMW…` marker, whose `B` is itself a hex digit.
   The simulator now announces `DIAGADR10` as well. Tests: `TryParse_GatewayAddressIsHex_AsSentByAnF36`,
   `TryParse_HexLettersInGatewayAddress_AreRead`, `TryParse_GatewayAddressWithoutDigits_ReturnsNull`.
2. **Discovery with Wi-Fi on found nothing (plan 01 review item I4 confirmed).** The single socket bound to
   `0.0.0.0` got no reply. A socket pinned to `en8` with `IP_BOUND_IF` got one within a few ms. The routing table had
   two `169.254` routes: an unscoped one on `en0` (Wi-Fi) and a scoped one on `en8`.
   Fix: one socket per IPv4 interface, bound to its address, and on macOS pinned with `IP_BOUND_IF` (option 25).
   That option must be set with `Socket.SetRawSocketOption`: the managed `SetSocketOption` rejects it with
   "Operation not supported". Tests: `DiscoverOnInterfaces_SocketBoundToInterface_StillReceivesTheReply`,
   `DiscoverOnInterfaces_InterfaceThatCannotBeUsed_IsSkipped`, `DiscoveryInterface_FromAddress_ComputesLinkLocalBroadcast`.
   **Confirmed on the car (same session, Wi-Fi still on):** `diag discover` found the car at `169.254.74.122`,
   gateway `0x10`, and `diag vin` without `--host` read the VIN.

## Still open

- **G30** (all checks), and **Windows** on both cars (firewall prompt, 3 s broadcast-reply window, self-assigned address).
- Gateway "busy" `7F xx 21` right after link-up: not seen today, but BmwCoder saw it on this car. Add a retry when it shows up in our own traffic.
