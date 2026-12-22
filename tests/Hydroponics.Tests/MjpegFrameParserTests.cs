using System.Text;
using Hydroponics.ApiClient.Camera;

namespace Hydroponics.Tests;

public class MjpegFrameParserTests
{
    private static readonly byte[] FrameA = [0xFF, 0xD8, 0x01, 0x02, 0xFF, 0xD9];
    private static readonly byte[] FrameB = [0xFF, 0xD8, 0x03, 0x04, 0x05, 0xFF, 0xD9];

    [Fact]
    public void Reads_two_jpegs_from_one_buffer()
    {
        var parser = new MjpegFrameParser();
        parser.Append(Concat(FrameA, FrameB));

        Assert.True(parser.TryReadFrame(out var first));
        Assert.Equal(FrameA, first);
        Assert.True(parser.TryReadFrame(out var second));
        Assert.Equal(FrameB, second);
        Assert.False(parser.TryReadFrame(out _));
    }

    [Fact]
    public void Waits_until_a_split_frame_is_complete()
    {
        var parser = new MjpegFrameParser();
        parser.Append(FrameA.AsSpan(0, 3));
        Assert.False(parser.TryReadFrame(out _));
        parser.Append(FrameA.AsSpan(3));
        Assert.True(parser.TryReadFrame(out var jpeg));
        Assert.Equal(FrameA, jpeg);
    }

    [Fact]
    public void Reads_multipart_parts_with_content_length()
    {
        var parser = new MjpegFrameParser();
        parser.SetBoundary(MjpegFrameParser.BoundaryFromContentType("multipart/x-mixed-replace; boundary=frame"));
        parser.Append(Part("frame", FrameA));
        parser.Append(Part("frame", FrameB));

        Assert.True(parser.TryReadFrame(out var first));
        Assert.Equal(FrameA, first);
        Assert.True(parser.TryReadFrame(out var second));
        Assert.Equal(FrameB, second);
    }

    [Fact]
    public void Boundary_can_split_across_chunks()
    {
        var parser = new MjpegFrameParser();
        parser.SetBoundary("mjpeg");
        var payload = Part("mjpeg", FrameA);
        parser.Append(payload.AsSpan(0, 8));
        Assert.False(parser.TryReadFrame(out _));
        parser.Append(payload.AsSpan(8));
        Assert.True(parser.TryReadFrame(out var jpeg));
        Assert.Equal(FrameA, jpeg);
    }

    private static byte[] Part(string boundary, byte[] jpeg)
    {
        var header = Encoding.ASCII.GetBytes(
            $"--{boundary}\r\nContent-Type: image/jpeg\r\nContent-Length: {jpeg.Length}\r\n\r\n");
        return Concat(header, jpeg, "\r\n"u8.ToArray());
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var length = parts.Sum(part => part.Length);
        var buffer = new byte[length];
        var offset = 0;
        foreach (var part in parts)
        {
            Buffer.BlockCopy(part, 0, buffer, offset, part.Length);
            offset += part.Length;
        }

        return buffer;
    }
}
