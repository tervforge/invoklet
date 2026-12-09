using System.Text;

namespace Invoklet.Debug;

/// <summary>
/// The framing of Debug Adapter Protocol messages: <c>Content-Length: {UTF-8 byte count}\r\n\r\n</c> and the JSON body,
/// with no trailing newline. A reader takes the header byte by byte up to the blank line, then exactly that many bytes
/// (as netcoredbg's own test client, VSCodeLocalDebuggerClient, does).
/// </summary>
internal static class DapFraming
{
    private const string ContentLengthPrefix = "Content-Length: ";

    public static byte[] Frame(string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var header = Encoding.ASCII.GetBytes($"{ContentLengthPrefix}{body.Length}\r\n\r\n");
        var message = new byte[header.Length + body.Length];
        header.CopyTo(message, 0);
        body.CopyTo(message, header.Length);
        return message;
    }

    /// <summary>The body of the next message; null at the end of the stream or for a header without a valid length.</summary>
    public static async Task<byte[]?> ReadBodyAsync(Stream stream, CancellationToken ct)
    {
        var singleByte = new byte[1];
        var headerBuf = new List<byte>(64);

        // 1. Read byte-by-byte until we see the \r\n\r\n separator.
        while (true)
        {
            int n = await stream.ReadAsync(singleByte.AsMemory(0, 1), ct).ConfigureAwait(false);
            if (n == 0) return null; // EOF — debugger exited

            headerBuf.Add(singleByte[0]);

            int len = headerBuf.Count;
            if (len >= 4
                && headerBuf[len - 4] == '\r'
                && headerBuf[len - 3] == '\n'
                && headerBuf[len - 2] == '\r'
                && headerBuf[len - 1] == '\n')
                break;
        }

        // 2. Parse "Content-Length: N" from the header.
        var headerStr = Encoding.ASCII.GetString(headerBuf.ToArray());
        int clIdx = headerStr.IndexOf(ContentLengthPrefix, StringComparison.OrdinalIgnoreCase);
        if (clIdx < 0) return null;

        int crIdx = headerStr.IndexOf('\r', clIdx + ContentLengthPrefix.Length);
        if (crIdx < 0) return null;

        if (!int.TryParse(
                headerStr.AsSpan(clIdx + ContentLengthPrefix.Length,
                                 crIdx - clIdx - ContentLengthPrefix.Length),
                out int contentLength))
            return null;

        // 3. Read exactly contentLength bytes for the JSON body.
        var bodyBytes = new byte[contentLength];
        int read = 0;
        while (read < contentLength)
        {
            int n = await stream.ReadAsync(bodyBytes.AsMemory(read, contentLength - read), ct).ConfigureAwait(false);
            if (n == 0) return null;
            read += n;
        }
        return bodyBytes;
    }
}
