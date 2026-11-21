using System.Buffers;
using System.Buffers.Binary;

namespace Diag.Protocols.Hsfz;

/// <summary>
/// One HSFZ frame: 4-byte big-endian payload length, 2-byte big-endian control word, payload.
/// For <see cref="HsfzControlWord.Diagnostic"/> and <see cref="HsfzControlWord.Ack"/> the payload
/// starts with the source and target address bytes.
/// </summary>
public readonly record struct HsfzFrame(HsfzControlWord Control, ReadOnlyMemory<byte> Payload)
{
    public const int HeaderLength = 6;
    public const int MaxPayloadLength = 1_048_576;

    public static HsfzFrame Diagnostic(byte source, byte target, ReadOnlySpan<byte> uds)
    {
        var payload = new byte[uds.Length + 2];
        payload[0] = source;
        payload[1] = target;
        uds.CopyTo(payload.AsSpan(2));
        return new HsfzFrame(HsfzControlWord.Diagnostic, payload);
    }

    public byte Source => AddressBytes()[0];

    public byte Target => AddressBytes()[1];

    public ReadOnlyMemory<byte> UdsData => Payload.Length >= 2 ? Payload[2..] : ReadOnlyMemory<byte>.Empty;

    public byte[] Encode()
    {
        var bytes = new byte[HeaderLength + Payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)Payload.Length);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)Control);
        Payload.Span.CopyTo(bytes.AsSpan(HeaderLength));
        return bytes;
    }

    /// <summary>
    /// Decodes one frame from the front of <paramref name="buffer"/>. On success the buffer is advanced
    /// past the frame; when the frame is incomplete the buffer is left untouched and false is returned.
    /// </summary>
    public static bool TryDecode(ref ReadOnlySequence<byte> buffer, out HsfzFrame frame)
    {
        frame = default;
        var reader = new SequenceReader<byte>(buffer);
        if (!reader.TryReadBigEndian(out int length) || !reader.TryReadBigEndian(out short control))
        {
            return false;
        }

        if ((uint)length > MaxPayloadLength)
        {
            throw new HsfzException(
                $"Received a message claiming {(uint)length} bytes, more than the {MaxPayloadLength}-byte limit. The connection data is corrupt.");
        }

        if (reader.Remaining < length)
        {
            return false;
        }

        var payload = buffer.Slice(reader.Position, length).ToArray();
        frame = new HsfzFrame((HsfzControlWord)(ushort)control, payload);
        buffer = buffer.Slice(HeaderLength + length);
        return true;
    }

    private ReadOnlySpan<byte> AddressBytes()
    {
        if (Payload.Length < 2)
        {
            throw new InvalidOperationException($"HSFZ {Control} frame has no source/target address bytes.");
        }

        return Payload.Span;
    }
}
