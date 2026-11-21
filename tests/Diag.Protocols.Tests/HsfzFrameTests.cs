using System.Buffers;
using Diag.Protocols.Hsfz;

namespace Diag.Protocols.Tests;

public class HsfzFrameTests
{
    private static readonly byte[] ReadVinFrame = [0x00, 0x00, 0x00, 0x05, 0x00, 0x01, 0xF4, 0x10, 0x22, 0xF1, 0x90];

    [Fact]
    public void Encode_DiagnosticReadVin_ProducesExactBytes()
    {
        var bytes = HsfzFrame.Diagnostic(0xF4, 0x10, [0x22, 0xF1, 0x90]).Encode();

        Assert.Equal(ReadVinFrame, bytes);
    }

    [Fact]
    public void TryDecode_CompleteFrame_ReturnsFrameAndConsumesBuffer()
    {
        var buffer = new ReadOnlySequence<byte>(ReadVinFrame);

        var ok = HsfzFrame.TryDecode(ref buffer, out var frame);

        Assert.True(ok);
        Assert.Equal(HsfzControlWord.Diagnostic, frame.Control);
        Assert.Equal(0xF4, frame.Source);
        Assert.Equal(0x10, frame.Target);
        Assert.Equal(new byte[] { 0x22, 0xF1, 0x90 }, frame.UdsData.ToArray());
        Assert.Equal(0, buffer.Length);
    }

    [Fact]
    public void TryDecode_PartialHeader_ReturnsFalseAndKeepsBuffer()
    {
        var buffer = new ReadOnlySequence<byte>(ReadVinFrame.AsMemory(0, 4));

        var ok = HsfzFrame.TryDecode(ref buffer, out _);

        Assert.False(ok);
        Assert.Equal(4, buffer.Length);
    }

    [Fact]
    public void TryDecode_PartialPayload_ReturnsFalse()
    {
        var buffer = new ReadOnlySequence<byte>(ReadVinFrame.AsMemory(0, 9));

        var ok = HsfzFrame.TryDecode(ref buffer, out _);

        Assert.False(ok);
        Assert.Equal(9, buffer.Length);
    }

    [Fact]
    public void TryDecode_TwoFramesInOneBuffer_DecodesBothInOrder()
    {
        var second = HsfzFrame.Diagnostic(0x10, 0xF4, [0x62, 0xF1, 0x90]).Encode();
        var buffer = new ReadOnlySequence<byte>([.. ReadVinFrame, .. second]);

        Assert.True(HsfzFrame.TryDecode(ref buffer, out var first));
        Assert.True(HsfzFrame.TryDecode(ref buffer, out var next));

        Assert.Equal(0xF4, first.Source);
        Assert.Equal(0x10, next.Source);
        Assert.Equal(0x62, next.UdsData.Span[0]);
        Assert.Equal(0, buffer.Length);
    }

    [Fact]
    public void TryDecode_LengthAboveMax_ThrowsHsfzException()
    {
        var buffer = new ReadOnlySequence<byte>(new byte[] { 0x00, 0x10, 0x00, 0x01, 0x00, 0x01 });

        Assert.Throws<HsfzException>(() => HsfzFrame.TryDecode(ref buffer, out _));
    }

    [Fact]
    public void TryDecode_AckFrame_ExposesSourceTargetAndEchoedData()
    {
        var buffer = new ReadOnlySequence<byte>(new byte[] { 0x00, 0x00, 0x00, 0x05, 0x00, 0x02, 0xF4, 0x10, 0x22, 0xF1, 0x90 });

        Assert.True(HsfzFrame.TryDecode(ref buffer, out var frame));

        Assert.Equal(HsfzControlWord.Ack, frame.Control);
        Assert.Equal(0xF4, frame.Source);
        Assert.Equal(0x10, frame.Target);
        Assert.Equal(new byte[] { 0x22, 0xF1, 0x90 }, frame.UdsData.ToArray());
    }

    [Fact]
    public void TryDecode_FrameSplitAcrossSegmentsInsideLengthField_Decodes()
    {
        var bytes = ReadVinFrame;
        var first = new Segment(bytes.AsMemory(0, 2));
        var last = first.Append(bytes.AsMemory(2, 5)).Append(bytes.AsMemory(7));
        var buffer = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);

        Assert.True(HsfzFrame.TryDecode(ref buffer, out var frame));

        Assert.Equal(0x10, frame.Target);
        Assert.Equal(new byte[] { 0x22, 0xF1, 0x90 }, frame.UdsData.ToArray());
        Assert.Equal(0, buffer.Length);
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory) => Memory = memory;

        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }
}
