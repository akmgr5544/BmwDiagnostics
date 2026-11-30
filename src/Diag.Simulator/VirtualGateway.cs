using System.Buffers;
using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Diag.Protocols.Hsfz;

namespace Diag.Simulator;

/// <summary>
/// A simulated car gateway on loopback: answers HSFZ vehicle-identification requests over UDP and
/// UDS ReadDataByIdentifier (0x22) requests over HSFZ/TCP, like an F/G-series car on an ENET cable.
/// </summary>
public sealed class VirtualGateway : IAsyncDisposable
{
    private const ushort VinDid = 0xF190;
    private const byte ReadDataByIdentifier = 0x22;
    private const byte ReadDtcInformation = 0x19;
    private const byte ReportDtcByStatusMask = 0x02;

    private readonly VirtualCar _car;
    private readonly TcpListener _listener;
    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _loops = [];
    private readonly HashSet<byte> _knownEcus;

    private VirtualGateway(VirtualCar car)
    {
        _car = car;
        _knownEcus =
        [
            car.GatewayAddress,
            .. car.Dids.Keys.Select(k => k.Ecu),
            .. car.Dtcs?.Keys ?? Enumerable.Empty<byte>(),
            .. car.SilentEcus ?? Enumerable.Empty<byte>(),
        ];
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
    }

    public int TcpPort => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public int UdpPort => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    /// <summary>When true, an HSFZ alive-check frame is sent before every diagnostic answer.</summary>
    public bool SendAliveCheckBeforeResponse { get; set; }

    public static Task<VirtualGateway> StartAsync(VirtualCar car, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var gateway = new VirtualGateway(car);
        gateway._listener.Start();
        gateway._loops.Add(Task.Run(gateway.AcceptLoopAsync));
        gateway._loops.Add(Task.Run(gateway.UdpLoopAsync));
        return Task.FromResult(gateway);
    }

    public string AnnouncementText => $"DIAGADR{_car.GatewayAddress:X2}BMWMAC001A37000000BMWVIN{_car.Vin}";

    private async Task UdpLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await _udp.ReceiveAsync(_stop.Token);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            var seq = new ReadOnlySequence<byte>(received.Buffer);
            try
            {
                if (!HsfzFrame.TryDecode(ref seq, out var frame) || frame.Control != HsfzControlWord.VehicleIdentRequest)
                {
                    continue;
                }
            }
            catch (HsfzException)
            {
                continue;
            }

            var reply = new HsfzFrame(HsfzControlWord.VehicleIdentRequest, Encoding.ASCII.GetBytes(AnnouncementText));
            await _udp.SendAsync(reply.Encode(), received.RemoteEndPoint, _stop.Token);
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }

            lock (_loops)
            {
                _loops.Add(Task.Run(() => ServeAsync(client)));
            }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        var stream = client.GetStream();
        var reader = PipeReader.Create(stream);
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var result = await reader.ReadAsync(_stop.Token);
                var buffer = result.Buffer;
                while (HsfzFrame.TryDecode(ref buffer, out var frame))
                {
                    if (frame.Control == HsfzControlWord.Diagnostic)
                    {
                        await HandleDiagnosticAsync(stream, frame);
                    }
                }

                reader.AdvanceTo(buffer.Start, buffer.End);
                if (result.IsCompleted)
                {
                    return;
                }
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
        catch (IOException)
        {
        }
        finally
        {
            await reader.CompleteAsync();
        }
    }

    private async Task HandleDiagnosticAsync(NetworkStream stream, HsfzFrame request)
    {
        var tester = request.Source;
        var ecu = request.Target;

        if (!_knownEcus.Contains(ecu))
        {
            await WriteAsync(stream, new HsfzFrame(HsfzControlWord.IncorrectDestinationAddress, request.Payload));
            return;
        }

        var uds = request.UdsData.ToArray();
        var echo = request.Payload[..Math.Min(request.Payload.Length, 5)];
        await WriteAsync(stream, new HsfzFrame(HsfzControlWord.Ack, echo));

        var answer = Answer(ecu, uds);
        if (answer is null)
        {
            return; // silent control unit: Ack, then nothing
        }

        var sid = uds.Length > 0 ? uds[0] : (byte)0;
        if (SendAliveCheckBeforeResponse)
        {
            await WriteAsync(stream, new HsfzFrame(HsfzControlWord.AliveCheck, ReadOnlyMemory<byte>.Empty));
        }

        for (var i = 0; i < _car.ResponsePendingCount; i++)
        {
            await WriteAsync(stream, HsfzFrame.Diagnostic(ecu, tester, [0x7F, sid, 0x78]));
        }

        await WriteAsync(stream, HsfzFrame.Diagnostic(ecu, tester, answer));
    }

    /// <summary>The UDS answer for a request, or null when the control unit is silent.</summary>
    private byte[]? Answer(byte ecu, byte[] uds)
    {
        if (_car.SilentEcus?.Contains(ecu) == true)
        {
            return null;
        }

        return uds switch
        {
            [ReadDataByIdentifier, _, _] => AnswerReadDid(ecu, uds),
            [ReadDtcInformation, ReportDtcByStatusMask, var mask] => AnswerReadDtcs(ecu, mask),
            _ => [0x7F, uds.Length > 0 ? uds[0] : (byte)0, 0x11],
        };
    }

    private byte[] AnswerReadDtcs(byte ecu, byte mask)
    {
        byte[] answer = [0x59, ReportDtcByStatusMask, 0xFF];
        if (_car.Dtcs?.TryGetValue(ecu, out var records) != true)
        {
            return answer;
        }

        foreach (var record in records!.Where(r => ((byte)r.Status & mask) != 0))
        {
            answer = [.. answer, (byte)(record.Code >> 16), (byte)(record.Code >> 8), (byte)record.Code, (byte)record.Status];
        }

        return answer;
    }

    private byte[] AnswerReadDid(byte ecu, byte[] uds)
    {
        var did = (ushort)((uds[1] << 8) | uds[2]);
        byte[]? data = null;
        if (ecu == _car.GatewayAddress && did == VinDid)
        {
            data = Encoding.ASCII.GetBytes(_car.Vin);
        }
        else if (_car.Dids.TryGetValue((ecu, did), out var stored))
        {
            data = stored;
        }

        return data is null ? [0x7F, 0x22, 0x31] : [0x62, uds[1], uds[2], .. data];
    }

    private async Task WriteAsync(NetworkStream stream, HsfzFrame frame) =>
        await stream.WriteAsync(frame.Encode(), _stop.Token);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        _udp.Dispose();
        Task[] loops;
        lock (_loops)
        {
            loops = [.. _loops];
        }

        try
        {
            await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            // Shutdown is best-effort; sockets are already closed.
        }

        _stop.Dispose();
    }
}
