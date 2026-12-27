namespace PhonePad;

/// <summary>A small timestamped log: the current file and one previous. Never throws. Thread-safe.</summary>
public sealed class FileLog(string path, long maxBytes = 1_000_000)
{
    private readonly object _gate = new();

    public string Path => path;

    public void Write(string message)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
                if (File.Exists(path) && new FileInfo(path).Length >= maxBytes)
                    File.Move(path, System.IO.Path.ChangeExtension(path, ".old.txt"), true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Losing a log line must never disturb the connection it describes.
            }
        }
    }
}
