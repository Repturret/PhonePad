using PhonePad;

public sealed class FileLogTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-log-{Guid.NewGuid():N}.txt");
    private string Old => Path.ChangeExtension(_path, ".old.txt");
    public void Dispose()
    {
        File.Delete(_path);
        File.Delete(Old);
    }

    [Fact]
    public void AppendsTimestampedLines()
    {
        var log = new FileLog(_path);
        log.Write("first");
        log.Write("second");
        var lines = File.ReadAllLines(_path);
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d first$", lines[0]);
    }

    [Fact]
    public void StartsOverWhenTooBigKeepingOnePreviousFile()
    {
        var log = new FileLog(_path, maxBytes: 100);
        for (var i = 0; i < 20; i++) log.Write($"line {i}");
        Assert.True(new FileInfo(_path).Length <= 140);
        Assert.True(File.Exists(Old));
        Assert.EndsWith("line 19", File.ReadAllLines(_path)[^1]);
    }

    [Fact]
    public void AnUnwritableFileDoesNotThrow()
    {
        Directory.CreateDirectory(_path);
        new FileLog(_path).Write("x");
        Directory.Delete(_path);
    }
}
