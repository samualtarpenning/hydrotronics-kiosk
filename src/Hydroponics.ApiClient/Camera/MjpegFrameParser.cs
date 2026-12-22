using System.Text;

namespace Hydroponics.ApiClient.Camera;

/// <summary>
/// Incremental <c>multipart/x-mixed-replace</c> reader. Yields complete JPEG frames and keeps
/// leftover bytes for the next chunk. Works with Content-Length parts and with SOI/EOI scanning.
/// </summary>
public sealed class MjpegFrameParser
{
    private readonly MemoryStream _buffer = new();
    private byte[]? _boundary;

    public string? Boundary { get; private set; }

    public void SetBoundary(string? boundary)
    {
        if (string.IsNullOrWhiteSpace(boundary))
            return;
        Boundary = boundary.Trim().Trim('"');
        _boundary = Encoding.ASCII.GetBytes("--" + Boundary);
    }

    public static string? BoundaryFromContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return null;
        foreach (var part in contentType.Split(';'))
        {
            var piece = part.Trim();
            if (!piece.StartsWith("boundary=", StringComparison.OrdinalIgnoreCase))
                continue;
            return piece["boundary=".Length..].Trim().Trim('"');
        }

        return null;
    }

    public void Append(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            return;
        _buffer.Write(data);
    }

    public bool TryReadFrame(out byte[] jpeg)
    {
        jpeg = [];
        var span = BufferSpan();
        if (span.Length < 4)
            return false;

        if (_boundary is { Length: > 0 } && TryReadMultipart(span, out jpeg, out var consumedMultipart))
        {
            Consume(consumedMultipart);
            return true;
        }

        if (TryReadJpeg(span, out jpeg, out var consumedJpeg))
        {
            Consume(consumedJpeg);
            return true;
        }

        TrimIfHuge();
        return false;
    }

    public void Reset()
    {
        _buffer.SetLength(0);
        _buffer.Position = 0;
    }

    private bool TryReadMultipart(ReadOnlySpan<byte> span, out byte[] jpeg, out int consumed)
    {
        jpeg = [];
        consumed = 0;
        var boundary = _boundary!;
        var start = IndexOf(span, boundary);
        if (start < 0)
            return false;

        var afterBoundary = start + boundary.Length;
        if (afterBoundary + 1 < span.Length && span[afterBoundary] == (byte)'-' && span[afterBoundary + 1] == (byte)'-')
        {
            consumed = afterBoundary + 2;
            return false;
        }

        var headerStart = SkipCrlf(span, afterBoundary);
        var headerEnd = IndexOf(span[headerStart..], "\r\n\r\n"u8);
        var separator = 4;
        if (headerEnd < 0)
        {
            headerEnd = IndexOf(span[headerStart..], "\n\n"u8);
            separator = 2;
        }

        if (headerEnd < 0)
            return false;

        var headers = Encoding.ASCII.GetString(span.Slice(headerStart, headerEnd));
        var bodyStart = headerStart + headerEnd + separator;
        var length = ContentLength(headers);
        if (length is int known)
        {
            if (span.Length < bodyStart + known)
                return false;
            var body = span.Slice(bodyStart, known);
            if (!LooksLikeJpeg(body))
            {
                consumed = bodyStart + known;
                return false;
            }

            jpeg = body.ToArray();
            consumed = bodyStart + known;
            return true;
        }

        var next = IndexOf(span[bodyStart..], boundary);
        if (next < 0)
            return TryReadJpeg(span[bodyStart..], out jpeg, out var jpegConsumed)
                && Assign(bodyStart + jpegConsumed, out consumed);

        var part = TrimTrailingCrlf(span.Slice(bodyStart, next));
        if (!LooksLikeJpeg(part))
        {
            consumed = bodyStart + next;
            return false;
        }

        jpeg = part.ToArray();
        consumed = bodyStart + next;
        return true;
    }

    private static bool TryReadJpeg(ReadOnlySpan<byte> span, out byte[] jpeg, out int consumed)
    {
        jpeg = [];
        consumed = 0;
        var soi = IndexOfJpegMarker(span, 0xD8);
        if (soi < 0)
            return false;
        var eoi = IndexOfJpegMarker(span[(soi + 2)..], 0xD9);
        if (eoi < 0)
            return false;
        var end = soi + 2 + eoi + 2;
        jpeg = span[soi..end].ToArray();
        consumed = end;
        return true;
    }

    private ReadOnlySpan<byte> BufferSpan()
    {
        if (!_buffer.TryGetBuffer(out var segment) || segment.Array is null)
            return ReadOnlySpan<byte>.Empty;
        return segment.Array.AsSpan(segment.Offset, (int)_buffer.Length);
    }

    private void Consume(int count)
    {
        if (count <= 0)
            return;
        var remaining = (int)_buffer.Length - count;
        if (remaining <= 0)
        {
            Reset();
            return;
        }

        if (!_buffer.TryGetBuffer(out var segment) || segment.Array is null)
        {
            Reset();
            return;
        }

        Buffer.BlockCopy(segment.Array, segment.Offset + count, segment.Array, segment.Offset, remaining);
        _buffer.SetLength(remaining);
        _buffer.Position = remaining;
    }

    private void TrimIfHuge()
    {
        if (_buffer.Length <= 2_000_000)
            return;
        var span = BufferSpan();
        var soi = IndexOfJpegMarker(span, 0xD8);
        if (soi > 0)
            Consume(soi);
        else if (_buffer.Length > 4_000_000)
            Reset();
    }

    private static int? ContentLength(string headers)
    {
        foreach (var line in headers.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(trimmed["Content-Length:".Length..].Trim(), out var length) && length > 0)
                return length;
        }

        return null;
    }

    private static bool LooksLikeJpeg(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8;

    private static int SkipCrlf(ReadOnlySpan<byte> span, int index)
    {
        if (index < span.Length && span[index] == (byte)'\r')
            index++;
        if (index < span.Length && span[index] == (byte)'\n')
            index++;
        return index;
    }

    private static ReadOnlySpan<byte> TrimTrailingCrlf(ReadOnlySpan<byte> span)
    {
        var end = span.Length;
        while (end > 0 && (span[end - 1] == (byte)'\n' || span[end - 1] == (byte)'\r'))
            end--;
        return span[..end];
    }

    private static int IndexOf(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        if (needle.IsEmpty || haystack.Length < needle.Length)
            return -1;
        return haystack.IndexOf(needle);
    }

    private static int IndexOfJpegMarker(ReadOnlySpan<byte> span, byte marker)
    {
        for (var i = 0; i < span.Length - 1; i++)
        {
            if (span[i] == 0xFF && span[i + 1] == marker)
                return i;
        }

        return -1;
    }

    private static bool Assign(int value, out int consumed)
    {
        consumed = value;
        return true;
    }
}
