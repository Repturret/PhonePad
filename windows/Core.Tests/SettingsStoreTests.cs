using PhonePad;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-settings-{Guid.NewGuid():N}.json");
    public void Dispose() => File.Delete(_path);

    [Fact]
    public void MissingFileGivesDefaults() => Assert.Equal(AppSettings.Default, SettingsStore.Load(_path));

    [Theory]
    [InlineData("{broken")]
    [InlineData("null")]
    [InlineData("""{"Translator":null}""")]
    public void CorruptFileGivesDefaults(string text)
    {
        File.WriteAllText(_path, text);
        Assert.Equal(AppSettings.Default, SettingsStore.Load(_path));
    }

    [Fact]
    public void RoundTripsAndClampsSpeed()
    {
        var settings = new AppSettings(
            TranslatorSettings.Default with { ScrollSpeed = 99, Up = SwipeAction.None, NaturalScroll = false },
            @"C:\x\PhonePad.exe");
        SettingsStore.Save(_path, settings);
        var loaded = SettingsStore.Load(_path);
        Assert.Equal(3.0, loaded.Translator.ScrollSpeed);
        Assert.Equal(SwipeAction.None, loaded.Translator.Up);
        Assert.False(loaded.Translator.NaturalScroll);
        Assert.Equal(@"C:\x\PhonePad.exe", loaded.FirewallRuleFor);
    }
}
