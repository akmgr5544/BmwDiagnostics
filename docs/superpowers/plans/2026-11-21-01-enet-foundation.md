# Plan 01: ENET Foundation (connect and read VIN) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A .NET 10 command-line tool that finds an F/G-series BMW over an ENET cable, connects to its gateway and reads the VIN with UDS, on Windows and macOS. It is backed by a simulated car so every test runs without a vehicle.

**Architecture:** The layers are pure-C# libraries:
- `Diag.Protocols`: HSFZ framing, vehicle-announcement parsing, a UDS client.
- `Diag.Transports`: ENET discovery over UDP 6811 and an HSFZ session over TCP 6801.
- `Diag.Simulator`: a virtual gateway that speaks the same wire protocol on loopback.
- `Diag.Cli`: wires these together.

Later plans add knowledge packs, services, safety and the Avalonia UI on top of these interfaces.

**Tech Stack:** .NET 10 (SDK 10.0.101 installed), C# latest, xUnit (template `xunit`), System.CommandLine 2.x, no other runtime dependencies.

**Spec:** `docs/superpowers/specs/2026-11-21-bmw-diagnostics-mvp-design.md` (§5 layering, §6a transport fallback). Background: `docs/research/bmw-diagnostic-tools.md` §1 (HSFZ).

**Plan series:** 01 ENET foundation (this plan) → 02 knowledge packs and fault codes → 03 safety guard and service functions → **04a screen mockups in OpenPencil, approved by the owner before any UI code** → 04 Avalonia app and connection wizard → 05 content pass on G30/F36.

## Global Constraints

- **No git commands.** No `git add`, `git commit` or anything else (`CLAUDE.md`). Each task ends with a checkpoint, not a commit.
- **Clean-room.** Write the code from ISO 14229 and the HSFZ description in research §1. Don't copy or link EdiabasLib or any GPL code. Add no BMW files.
- **Platforms.** `net10.0`, and it must build and run on Windows 10/11 and macOS (arm64 and x64). No admin rights. No OS-specific APIs except where a task says so.
- **Naming.** Use the `Diag.*` namespaces and project names. No "BMW" in user-visible product names.
- **Build settings.** `Nullable` enabled, `TreatWarningsAsErrors` true, `ImplicitUsings` enabled. These go in `Directory.Build.props`.
- **Error messages.** Human-readable. The "no car" message is exactly: `No car found: is the ignition on? Is the cable in the OBD port under the dashboard?`
- **VIN privacy.** Simulator test data uses fake VINs (`WBA00000000000001`-style, 17 characters). Never commit a real VIN.

## Review Focus

1. **TCP gives you a frame in pieces, or several frames at once.** The HSFZ decoder must handle partial headers, partial payloads and two frames in one buffer. (Task 1 tests.)
2. **The car answers "response pending" (`7F xx 78`) one or more times before the real answer.** The UDS client keeps waiting, using the long timeout P2*, and doesn't fail early. (Task 6 tests.)
3. **Other traffic between request and response:** HSFZ acks, alive checks, or answers from a different control unit. The client must skip these and return only the matching response. (Tasks 4 and 6 tests.)
4. **No car, or several network adapters (Wi-Fi plus USB Ethernet).** Discovery covers every IPv4 interface, returns an empty list within the timeout, and the CLI prints the exact "no car" message. (Tasks 5 and 7 tests.)
5. **Bad input from the wire:** an announcement without `BMWVIN`, a length field over the limit, or an HSFZ error control word. The code returns `null` or raises `HsfzException` with a readable message, never crashes or hangs. (Tasks 1, 2 and 4 tests.)

## File Structure

```
Diag.slnx
Directory.Build.props
src/Diag.Protocols/        Hsfz/HsfzControlWord.cs, Hsfz/HsfzFrame.cs, Hsfz/HsfzException.cs,
                           Hsfz/VehicleAnnouncement.cs,
                           Uds/UdsResponse.cs, Uds/UdsNegativeResponseException.cs, Uds/UdsClient.cs,
                           Transport/IDiagTransport.cs, Transport/DiagMessage.cs
src/Diag.Transports/       Enet/EnetTransport.cs, Enet/EnetDiscovery.cs
src/Diag.Simulator/        VirtualCar.cs, VirtualGateway.cs
src/Diag.Cli/              Program.cs, Commands/DiscoverCommand.cs, Commands/VinCommand.cs
tests/Diag.Protocols.Tests/   HsfzFrameTests.cs, VehicleAnnouncementTests.cs, UdsClientTests.cs
tests/Diag.Transports.Tests/  VirtualGatewayTests.cs, EnetTransportTests.cs, EnetDiscoveryTests.cs
tests/Diag.Cli.Tests/         CliTests.cs
docs/notes/enet-car-findings.md      (written in Task 8)
```

`IDiagTransport` lives in `Diag.Protocols` so that `UdsClient` doesn't depend on any concrete transport.

---

### Task 1: Solution scaffold and HSFZ frame codec

**Files:**
- Create: `Diag.slnx`, `Directory.Build.props`, `src/Diag.Protocols/Diag.Protocols.csproj`, `src/Diag.Protocols/Hsfz/HsfzControlWord.cs`, `src/Diag.Protocols/Hsfz/HsfzFrame.cs`, `src/Diag.Protocols/Hsfz/HsfzException.cs`
- Test: `tests/Diag.Protocols.Tests/HsfzFrameTests.cs`

**Interfaces:**
- Produces:
  - `enum HsfzControlWord : ushort`, with these values:
    - `Diagnostic = 0x0001`, `Ack = 0x0002`
    - `VehicleIdentRequest = 0x0011`, `AliveCheck = 0x0012`
    - `IncorrectTesterAddress = 0x0040`, `IncorrectControlWord = 0x0041`, `IncorrectFormat = 0x0042`, `IncorrectDestinationAddress = 0x0043`, `MessageTooLarge = 0x0044`, `DiagnosticAppNotReady = 0x0045`
  - `readonly record struct HsfzFrame(HsfzControlWord Control, ReadOnlyMemory<byte> Payload)`, with:
    - `static HsfzFrame Diagnostic(byte source, byte target, ReadOnlySpan<byte> uds)`
    - `byte Source`, `byte Target` (payload[0], payload[1]; throw `InvalidOperationException` if the payload is shorter than 2)
    - `ReadOnlyMemory<byte> UdsData` (payload from index 2)
    - `byte[] Encode()`
    - `static bool TryDecode(ref ReadOnlySequence<byte> buffer, out HsfzFrame frame)`
    - `const int MaxPayloadLength = 1_048_576`
  - `class HsfzException(string message, HsfzControlWord? control = null) : Exception`

Wire format: a 4-byte big-endian payload length, then a 2-byte big-endian control word, then the payload. For `Diagnostic` and `Ack`, the payload starts with source then target.

- [ ] **Step 1: Scaffold.**
  - Create `Directory.Build.props` with `net10.0`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true` and `LangVersion=latest`.
  - Create the classlib `src/Diag.Protocols` and the xunit project `tests/Diag.Protocols.Tests` (referencing it).
  - Create `Diag.slnx` and add both.
  - Run `dotnet build Diag.slnx`. Expected: `Build succeeded` with 0 warnings.

- [ ] **Step 2: Write the failing tests** in `HsfzFrameTests`:
  - `Encode_DiagnosticReadVin_ProducesExactBytes`:
    - `HsfzFrame.Diagnostic(0xF4, 0x10, [0x22, 0xF1, 0x90]).Encode()` equals `00 00 00 05 00 01 F4 10 22 F1 90`.
  - `TryDecode_CompleteFrame_ReturnsFrameAndConsumesBuffer`:
    - Decoding the bytes above gives `Control == Diagnostic`, `Source == 0xF4`, `Target == 0x10`, `UdsData == [22 F1 90]`, and the buffer is empty afterwards.
  - `TryDecode_PartialHeader_ReturnsFalseAndKeepsBuffer`:
    - 4 bytes only gives `false`, with the buffer length still 4.
  - `TryDecode_PartialPayload_ReturnsFalse`:
    - The header claims 5 bytes but only 3 are present.
  - `TryDecode_TwoFramesInOneBuffer_DecodesBothInOrder`.
  - `TryDecode_LengthAboveMax_ThrowsHsfzException`:
    - The length field is `0x00100001`.
  - `TryDecode_AckFrame_ExposesSourceTargetAndEchoedData`:
    - `00 00 00 05 00 02 F4 10 22 F1 90` gives `Control == Ack`.

- [ ] **Step 3: Run.** `dotnet test tests/Diag.Protocols.Tests`. Expected: FAIL (types missing).

- [ ] **Step 4: Implement** `HsfzControlWord`, `HsfzFrame` and `HsfzException`.
  - Use `SequenceReader<byte>` for decoding and `BinaryPrimitives` for big-endian values.
  - Copy the payload out of the sequence so it doesn't alias the pipe buffer.

- [ ] **Step 5: Run.** `dotnet test tests/Diag.Protocols.Tests`. Expected: all PASS.

- [ ] **Checkpoint.** Tell the owner Task 1 is done. Don't commit (repo rule).

---

### Task 2: Vehicle announcement parser

**Files:**
- Create: `src/Diag.Protocols/Hsfz/VehicleAnnouncement.cs`
- Test: `tests/Diag.Protocols.Tests/VehicleAnnouncementTests.cs`

**Interfaces:**
- Produces:
  - `sealed record VehicleAnnouncement(string Vin, byte GatewayAddress, string? MacAddress, IPAddress Address)`
  - `static VehicleAnnouncement? TryParse(ReadOnlySpan<byte> payload, IPAddress from)`

The payload is ASCII of the form `DIAGADR<n>BMWMAC<12 hex>BMWVIN<17 chars>`. `<n>` is the gateway address in decimal (`DIAGADR16` means `0x10`). Treat the `BMWMAC` field as optional. Task 8 verifies the exact format on the cars.

- [ ] **Step 1: Write the failing tests:**
  - `TryParse_FullAnnouncement_ReturnsVinGatewayAndMac`:
    - `"DIAGADR16BMWMAC001A37112233BMWVINWBA00000000000001"` gives `Vin == "WBA00000000000001"`, `GatewayAddress == 0x10`, `MacAddress == "001A37112233"`.
  - `TryParse_WithoutMac_StillReturnsVin`.
  - `TryParse_MissingVin_ReturnsNull`.
  - `TryParse_VinShorterThan17_ReturnsNull`.
  - `TryParse_NonAsciiGarbage_ReturnsNull`.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement** `VehicleAnnouncement.TryParse`. Search for the keyword markers, not fixed offsets.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 3: Virtual gateway (simulator)

**Files:**
- Create: `src/Diag.Simulator/Diag.Simulator.csproj` (references Diag.Protocols), `VirtualCar.cs`, `VirtualGateway.cs`
- Create: `tests/Diag.Transports.Tests/Diag.Transports.Tests.csproj` (references Simulator; Task 4 adds the Transports reference)
- Test: `tests/Diag.Transports.Tests/VirtualGatewayTests.cs`

**Interfaces:**
- Consumes: `HsfzFrame` and `HsfzControlWord` (Task 1).
- Produces:
  - `sealed record VirtualCar(string Vin, byte GatewayAddress, IReadOnlyDictionary<(byte Ecu, ushort Did), byte[]> Dids, int ResponsePendingCount = 0)`.
    - The gateway also serves `(GatewayAddress, 0xF190)` from `Vin` automatically.
  - `sealed class VirtualGateway : IAsyncDisposable`, with:
    - `static Task<VirtualGateway> StartAsync(VirtualCar car, CancellationToken ct = default)`
    - `int TcpPort`, `int UdpPort` (ephemeral, bound to `IPAddress.Loopback`)
    - `bool SendAliveCheckBeforeResponse { get; set; }` (for the Review Focus item 3 tests)

Behaviour on TCP, for each received `Diagnostic` frame:
1. Reply with an `Ack` frame that echoes the source, target and the first 3 UDS bytes.
2. If the target is not a known ECU (the gateway, or any ECU key in `Dids`), send a `IncorrectDestinationAddress` frame instead.
3. Otherwise, for `0x22 <did-hi> <did-lo>`:
   - send `ResponsePendingCount` frames of `7F 22 78`, then the positive response `62 <did-hi> <did-lo> <data>`;
   - if the DID is unknown, send `7F 22 31`;
   - for any other service, send `7F <sid> 11`.

Responses go from the ECU to the tester, with source and target swapped.

On UDP, answer any `VehicleIdentRequest` (empty payload) with a `VehicleIdentRequest`-control frame whose payload is the announcement ASCII for `car`.

- [ ] **Step 1: Write the failing tests.** Use a raw `TcpClient` and `UdpClient` together with the Task 1 codec:
  - `ReadVin_ReturnsAckThenPositiveResponseWithVin`.
  - `UnknownDid_ReturnsNrc31`.
  - `UnknownTarget_ReturnsIncorrectDestinationAddress`.
  - `ResponsePendingCount2_SendsTwo78sBeforeAnswer`.
  - `UdpIdentRequest_ReturnsAnnouncementContainingVin`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Transports.Tests`. Expected: FAIL.
- [ ] **Step 3: Implement** with `TcpListener` and a `PipeReader` per connection, and a `UdpClient` receive loop. Make sure disposing stops both and frees the ports.
- [ ] **Step 4: Run.** Expected: PASS. The tests finish in under 5 s total.
- [ ] **Checkpoint.** No commit.

---

### Task 4: ENET transport (HSFZ over TCP)

**Files:**
- Create: `src/Diag.Protocols/Transport/IDiagTransport.cs`, `src/Diag.Protocols/Transport/DiagMessage.cs`, `src/Diag.Transports/Diag.Transports.csproj`, `src/Diag.Transports/Enet/EnetTransport.cs`
- Test: `tests/Diag.Transports.Tests/EnetTransportTests.cs`

**Interfaces:**
- Consumes: `HsfzFrame`, `HsfzException` (Task 1), `VirtualGateway` (Task 3).
- Produces:
  - `readonly record struct DiagMessage(byte Source, byte Target, ReadOnlyMemory<byte> Data)`.
  - `interface IDiagTransport : IAsyncDisposable`, with:
    - `Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct)`
    - `Task<DiagMessage> ReceiveAsync(CancellationToken ct)`
  - `sealed class EnetTransport : IDiagTransport`, with:
    - `static Task<EnetTransport> ConnectAsync(IPAddress host, int port = 6801, CancellationToken ct = default)`

`ReceiveAsync` returns only `Diagnostic` frames, as `DiagMessage`:
- It silently skips `Ack` and `AliveCheck`. (How to answer an alive check is verified in Task 8; until then, log it and ignore it.)
- It throws `HsfzException` with the control word and a readable message for the `0x0040`–`0x0045` error words.
- Connect timeout: 5 s, and on timeout it throws `HsfzException("Could not connect to the car's gateway at {host}:{port}.")`.

- [ ] **Step 1: Write the failing tests** against `VirtualGateway`:
  - `SendReadVin_ReceiveReturnsDiagnosticFromGateway_SkippingAck`.
  - `AliveCheckBeforeResponse_IsSkipped`.
  - `UnknownTarget_ThrowsHsfzExceptionWithControl0x43`.
  - `ConnectToClosedPort_ThrowsHsfzExceptionWithReadableMessage`.
  - `Dispose_ThenReceive_ThrowsObjectDisposedException`.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement** with `Socket`/`NetworkStream`, a `PipeReader` and the Task 1 decoder. Writes are serialized with a `SemaphoreSlim`.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 5: ENET discovery (UDP 6811)

**Files:**
- Create: `src/Diag.Transports/Enet/EnetDiscovery.cs`
- Test: `tests/Diag.Transports.Tests/EnetDiscoveryTests.cs`

**Interfaces:**
- Consumes: `VehicleAnnouncement.TryParse` (Task 2), `HsfzFrame` (Task 1), `VirtualGateway.UdpPort` (Task 3).
- Produces:
  - `static class EnetDiscovery`, with:
    - `Task<IReadOnlyList<VehicleAnnouncement>> DiscoverAsync(TimeSpan timeout, CancellationToken ct = default)`. This sends an empty `VehicleIdentRequest` frame to the broadcast address of every operational IPv4 interface, plus `255.255.255.255`, on port 6811.
    - `Task<IReadOnlyList<VehicleAnnouncement>> DiscoverAsync(IEnumerable<IPEndPoint> targets, TimeSpan timeout, CancellationToken ct = default)`. This is the unicast overload used by tests and by `--host`.
  - Results are de-duplicated by VIN. Interfaces with a 169.254.x.x address are listed first.

- [ ] **Step 1: Write the failing tests:**
  - `DiscoverUnicast_Simulator_ReturnsOneVehicleWithVin`:
    - Target `127.0.0.1:{gateway.UdpPort}`.
  - `DiscoverUnicast_NoResponder_ReturnsEmptyWithinTimeout`:
    - 300 ms timeout, and the call returns in under 1 s.
  - `DiscoverUnicast_TwoAnswersSameVin_ReturnsOne`:
    - The same target is listed twice.
  - `GarbageReply_IsIgnored`:
    - A raw `UdpClient` replies `"hello"`.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.** Enumerate interfaces with `NetworkInterface.GetAllNetworkInterfaces()`, computing broadcast as address OR NOT mask. Use one `UdpClient` with `EnableBroadcast = true`, and collect replies until the timeout.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 6: UDS client

**Files:**
- Create: `src/Diag.Protocols/Uds/UdsResponse.cs`, `src/Diag.Protocols/Uds/UdsNegativeResponseException.cs`, `src/Diag.Protocols/Uds/UdsClient.cs`
- Test: `tests/Diag.Protocols.Tests/UdsClientTests.cs` (uses an in-memory fake `IDiagTransport` defined in the test project), plus one integration test in `tests/Diag.Transports.Tests/EnetTransportTests.cs`.

**Interfaces:**
- Consumes: `IDiagTransport`, `DiagMessage` (Task 4).
- Produces:
  - `readonly record struct UdsResponse(byte ServiceId, ReadOnlyMemory<byte> Data)`. This is a positive response; `Data` excludes the response SID.
  - `class UdsNegativeResponseException(byte serviceId, byte responseCode) : Exception`. Its `Message` includes a readable name for the common response codes `0x11`, `0x12`, `0x13`, `0x22`, `0x31`, `0x33`, `0x7F`.
  - `sealed class UdsClient(IDiagTransport transport, byte testerAddress = 0xF4)`, with:
    - `TimeSpan P2 = 2 s`, `TimeSpan P2Star = 5 s` (settable properties)
    - `Task<UdsResponse> SendAsync(byte target, ReadOnlyMemory<byte> request, CancellationToken ct)`
    - `Task<byte[]> ReadDataByIdentifierAsync(byte target, ushort did, CancellationToken ct)`. This checks that the echoed DID matches, and returns only the data.
    - `Task<string> ReadVinAsync(byte target, CancellationToken ct)`. This reads DID `0xF190` and returns ASCII, trimmed, 17 characters, or throws `FormatException`.

Matching rule: a response belongs to the request when `message.Source == target` and its first byte is `SID + 0x40`, or it's `7F SID …`. Anything else is skipped. On `7F SID 78`, keep waiting with the P2* timeout, for any number of repeats. A timeout throws `TimeoutException("The car did not answer in time (target 0x{target:X2}).")`.

- [ ] **Step 1: Write the failing tests:**
  - `ReadVin_PositiveResponse_ReturnsVin`.
  - `ResponsePendingThreeTimes_ThenPositive_ReturnsResult`:
    - With `P2 = 100 ms` and `P2Star = 500 ms`, the fake delays each 78 by 50 ms.
  - `NegativeResponse31_ThrowsWithServiceAndCode`:
    - `ServiceId == 0x22`, `ResponseCode == 0x31`.
  - `ResponseFromOtherEcu_IsSkipped`.
  - `NoResponse_ThrowsTimeoutAfterP2`.
  - `ReadDataByIdentifier_EchoedDidMismatch_ThrowsFormatException`.
  - Integration test `UdsClientOverEnet_ReadsVinFromVirtualGateway_WithResponsePending2`.
- [ ] **Step 2: Run** both test projects. Expected: FAIL.
- [ ] **Step 3: Implement** `UdsClient`. Send through the transport with `source = testerAddress`. Run the receive loop under a linked `CancellationTokenSource` whose timeout resets to P2* after each `78`.
- [ ] **Step 4: Run.** `dotnet test Diag.slnx`. Expected: all PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 7: Command-line tool

**Files:**
- Create: `src/Diag.Cli/Diag.Cli.csproj` (exe, assembly name `diag`, references Transports, Protocols and Simulator), `Program.cs`, `Commands/DiscoverCommand.cs`, `Commands/VinCommand.cs`
- Test: `tests/Diag.Cli.Tests/CliTests.cs`

**Interfaces:**
- Consumes: `EnetDiscovery`, `EnetTransport`, `UdsClient`, `VirtualGateway`.
- Produces:
  - `static Task<int> Program.RunAsync(string[] args, TextWriter output, TextWriter error)`. This is a testable entry point; `Main` calls it with the console writers.
  - Commands:
    - `diag discover [--timeout <seconds>=3]`. Prints one line per car: `Found car VIN <vin> at <ip> (gateway 0x<addr>)`.
    - `diag vin [--host <ip>] [--tester <hex>=F4] [--target <hex>]`:
      - without `--host`, it discovers first and uses the first car;
      - the target defaults to the announced gateway address, otherwise `0x10`;
      - it prints `VIN: <vin>`.
    - `--sim`, valid on both commands, starts a `VirtualGateway` with the fake VIN `WBA00000000000001` and runs against it.
  - Exit codes: 0 for success, 2 for no car found (prints the exact "no car" message from Global Constraints to `error`), 3 for a communication error (prints the exception's readable message).

- [ ] **Step 1: Write the failing tests:**
  - `Vin_Sim_PrintsFakeVin_ExitCode0`.
  - `Discover_Sim_PrintsFoundLine`.
  - `Vin_ClosedPort_PrintsConnectMessage_ExitCode3`:
    - Run with `--host 127.0.0.1` and a hidden `--port <unused port>`.
    - `error` contains `Could not connect to the car's gateway`, and the exit code is 3.
  - `Discover_NothingFound_PrintsNoCarMessage_ExitCode2`:
    - Run with `--timeout 0.3` and a hidden `--targets 127.0.0.1:<unused port>`.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement** the commands with System.CommandLine 2.x.
- [ ] **Step 4: Run.** `dotnet test Diag.slnx`. Expected: all PASS. Then run `dotnet run --project src/Diag.Cli -- vin --sim`. Expected output: `VIN: WBA00000000000001`.
- [ ] **Checkpoint.** No commit.

---

### Task 8: Verify on the real cars (Windows and macOS). Manual, with the owner.

This is the spike from the spec. Its job is to confirm the assumptions this plan made, on real hardware.

**Files:**
- Create: `docs/notes/enet-car-findings.md` (no real VINs; mask them as `WBA…last4`)

- [ ] **Step 1: Build and run on macOS.**
  - Plug in the ENET cable and a USB-Ethernet adapter. The car's ignition is on and the engine off.
  - Run `dotnet run --project src/Diag.Cli -- discover`. Expected: one `Found car` line, and the Mac's adapter has a 169.254.x.x address. If macOS asks for local-network permission, allow it, and write down that the prompt appeared.
- [ ] **Step 2:** On the same Mac, run `dotnet run --project src/Diag.Cli -- vin`. Expected: `VIN: <17 chars>` matching the car.
- [ ] **Step 3: Repeat steps 1–2 on Windows.** Write down any firewall prompt and whether the adapter self-assigned a 169.254 address.
- [ ] **Step 4: Repeat on the second car**, so the G30 and the F36 are both done.
- [ ] **Step 4b: Run the review follow-up checks** from the plan-01 final review:
  - **Mac with Wi-Fi ON and the USB-Ethernet adapter**, plus Thunderbolt Bridge if present: does `discover` still find the car? If not, implement per-interface sockets (bind each socket to the interface's address, and on macOS also set `IP_BOUND_IF`), plus a TCP bound-interface, test-first with the car as evidence.
  - **Hold a session open for 60 s idle, then read the VIN again.** Record any alive-check frames and whether the gateway drops the session without an answer.
  - **Record every HSFZ control word seen**, and the exact announcement bytes in hex (padding or terminators).
  - **Windows:** note whether discovery replies arrive within the firewall's roughly 3 s broadcast-reply window.
- [ ] **Step 5: Record findings** in `docs/notes/enet-car-findings.md`:
  - whether the car answered on HSFZ 6801 or only on DoIP 13400;
  - the exact announcement format;
  - the gateway address;
  - whether tester address `0xF4` was accepted;
  - whether alive checks arrived and what reply, if any, the gateway expected;
  - timings seen;
  - the OS prompts.
- [ ] **Step 6: Decide.**
  - If a car needs DoIP (spec §6a), stop and write Plan 01b (DoIP transport plus a simulator) before Plan 02.
  - If any assumption in Tasks 1–5 was wrong (control words, announcement format, tester address), fix it with a failing test first, then the code, then rerun steps 1–4.
- [ ] **Checkpoint.** Report the findings to the owner. No commit unless the owner asks.
