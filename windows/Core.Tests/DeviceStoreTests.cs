using PhonePad;

public sealed class DeviceStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-{Guid.NewGuid():N}.json");
    public void Dispose() => File.Delete(_path);

    [Fact]
    public void StoredFileHasNoRawToken()
    {
        var token = new DeviceStore(_path).Issue("d-1", "Pixel");
        Assert.Equal(64, token.Length);
        Assert.DoesNotContain(token, File.ReadAllText(_path));
    }

    [Fact]
    public void VerifyAfterReload()
    {
        var token = new DeviceStore(_path).Issue("d-1", "Pixel");
        var again = new DeviceStore(_path);
        Assert.True(again.Verify("d-1", token));
        Assert.False(again.Verify("d-2", token));
        Assert.False(again.Verify("d-1", new string('0', 64)));
    }

    [Fact]
    public void RemovedDeviceFailsVerify()
    {
        var store = new DeviceStore(_path);
        var token = store.Issue("d-1", "Pixel");
        store.Remove("d-1");
        Assert.False(store.Verify("d-1", token));
        Assert.Empty(store.List());
    }

    [Fact]
    public void CorruptFileStartsEmpty()
    {
        File.WriteAllText(_path, "{not json");
        Assert.Empty(new DeviceStore(_path).List());
    }
}
