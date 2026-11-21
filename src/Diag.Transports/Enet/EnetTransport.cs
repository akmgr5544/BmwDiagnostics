using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;
using Diag.Protocols.Hsfz;
using Diag.Protocols.Transport;

namespace Diag.Transports.Enet;

/// <summary>HSFZ diagnostic session over TCP to an F/G-series gateway (ENET cable).</summary>
public sealed class EnetTransport : IDiagTransport
{
    public const int DefaultPort = 6801;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    private readonly Socket _socket;
    private readonly NetworkStream _stream;
    private readonly PipeReader _reader;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private bool _disposed;

    private EnetTransport(Socket socket)
    {
        _socket = socket;
        _stream = new NetworkStream(socket, ownsSocket: true);
        _reader = PipeReader.Create(_stream);
    }

    public static async Task<EnetTransport> ConnectAsync(IPAddress host, int port = DefaultPort, CancellationToken ct = default)
    {
        var socket = new Socket(host.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectTimeout);
        try
        {
            await socket.ConnectAsync(new IPEndPoint(host, port), timeout.Token);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            socket.Dispose();
            throw new HsfzException($"Could not connect to the car's gateway at {host}:{port}.");
        }

        return new EnetTransport(socket);
    }

    public async Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var bytes = HsfzFrame.Diagnostic(source, target, data.Span).Encode();
        await _writeLock.WaitAsync(ct);
        try
        {
            await _stream.WriteAsync(bytes, ct);
        }
        catch (Exception ex) when (ex is IOException or SocketException)
        {
            throw ConnectionLost(ex);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<DiagMessage> ReceiveAsync(CancellationToken ct)
    {
        while (true)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ReadResult result;
            try
            {
                result = await _reader.ReadAsync(ct);
            }
            catch (Exception ex) when (ex is IOException or SocketException)
            {
                throw ConnectionLost(ex);
            }

            var buffer = result.Buffer;
            while (TryDecode(ref buffer, out var frame))
            {
                switch (frame.Control)
                {
                    case HsfzControlWord.Diagnostic when frame.Payload.Length < 2:
                        _reader.AdvanceTo(buffer.Start);
                        throw new HsfzException(
                            "The car's gateway sent a diagnostic message without addresses.", HsfzControlWord.IncorrectFormat);
                    case HsfzControlWord.Diagnostic:
                        // More frames may already sit in the buffer: mark only what we consumed as examined,
                        // otherwise the next read would wait for new bytes and miss them.
                        _reader.AdvanceTo(buffer.Start);
                        return new DiagMessage(frame.Source, frame.Target, frame.UdsData);
                    case HsfzControlWord.Ack:
                    case HsfzControlWord.AliveCheck:
                        // Housekeeping. How (or whether) to answer alive checks is verified on the car (plan Task 8).
                        continue;
                    default:
                        _reader.AdvanceTo(buffer.Start);
                        throw ErrorFor(frame);
                }
            }

            _reader.AdvanceTo(buffer.Start, buffer.End);

            if (result.IsCompleted)
            {
                throw new HsfzException("The car's gateway closed the connection.");
            }
        }
    }

    private bool TryDecode(ref System.Buffers.ReadOnlySequence<byte> buffer, out HsfzFrame frame)
    {
        try
        {
            return HsfzFrame.TryDecode(ref buffer, out frame);
        }
        catch (HsfzException)
        {
            // Corrupt length field: release the reader so disposal works; the session is unusable.
            _reader.AdvanceTo(buffer.End);
            throw;
        }
    }

    private static HsfzException ConnectionLost(Exception inner) =>
        new($"The connection to the car was lost ({inner.Message}). Is the ignition still on and the cable plugged in?");

    private static HsfzException ErrorFor(HsfzFrame frame)
    {
        var target = frame.Payload.Length >= 2 ? $"0x{frame.Payload.Span[1]:X2}" : "the requested address";
        var message = frame.Control switch
        {
            HsfzControlWord.IncorrectTesterAddress => "The car's gateway rejected this tool's tester address.",
            HsfzControlWord.IncorrectControlWord => "The car's gateway did not understand the message type.",
            HsfzControlWord.IncorrectFormat => "The car's gateway rejected a badly formatted message.",
            HsfzControlWord.IncorrectDestinationAddress => $"The car's gateway does not know a control unit at address {target}.",
            HsfzControlWord.MessageTooLarge => "The car's gateway rejected a message as too large.",
            HsfzControlWord.DiagnosticAppNotReady => "The car's gateway is not ready for diagnostics yet. Is the ignition on?",
            _ => $"The car's gateway sent an unexpected message type 0x{(ushort)frame.Control:X4}.",
        };
        return new HsfzException(message, frame.Control);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _reader.CompleteAsync();
        await _stream.DisposeAsync();
        _writeLock.Dispose();
    }
}
