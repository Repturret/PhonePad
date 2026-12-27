using System.Text;

namespace PhonePad;

/// <summary>Reads newline-terminated lines, refusing any longer than the protocol limit.</summary>
internal sealed class LineReader(Stream stream)
{
    private readonly byte[] _buffer = new byte[Ports.MaxLineBytes];
    private int _length;

    /// <summary>Next line, or null at end of stream.</summary>
    public async Task<string?> ReadAsync(CancellationToken ct)
    {
        while (true)
        {
            var end = Array.IndexOf(_buffer, (byte)'\n', 0, _length);
            if (end >= 0)
            {
                var line = Encoding.UTF8.GetString(_buffer, 0, end);
                _length -= end + 1;
                Array.Copy(_buffer, end + 1, _buffer, 0, _length);
                return line;
            }
            if (_length == _buffer.Length) throw new ProtocolException("line too long");
            var read = await stream.ReadAsync(_buffer.AsMemory(_length), ct);
            if (read == 0) return null;
            _length += read;
        }
    }
}
