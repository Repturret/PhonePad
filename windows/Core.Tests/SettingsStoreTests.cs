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

public sealed class PhoneSettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-phone-{Guid.NewGuid():N}.json");
    public void Dispose() => File.Delete(_path);

    [Theory]
    [InlineData(99, "sideways", 5.0, "auto")]
    [InlineData(0, null, 0.5, "auto")]
    [InlineData(1.5, "portraitReverse", 1.5, "portraitReverse")]
    public void SensitivityAndOrientationAreChecked(double sensitivity, string? orientation, double s, string o)
    {
        SettingsStore.Save(_path, AppSettings.Default with
        {
            Translator = TranslatorSettings.Default with { PointerSensitivity = sensitivity },
            Orientation = orientation!,
        });
        var loaded = SettingsStore.Load(_path);
        Assert.Equal(s, loaded.Translator.PointerSensitivity);
        Assert.Equal(o, loaded.Orientation);
    }

    [Fact]
    public void FileFromBeforeTheseSettingsKeepsItsValues()
    {
        File.WriteAllText(_path, """{"Translator":{"NaturalScroll":false,"ScrollSpeed":2,"Up":0,"Down":1,"Left":2,"Right":3},"FirewallRuleFor":"x"}""");
        var loaded = SettingsStore.Load(_path);
        Assert.Equal(1.0, loaded.Translator.PointerSensitivity);
        Assert.Equal("auto", loaded.Orientation);
        Assert.Equal(2.0, loaded.Translator.ScrollSpeed);
    }
}

public sealed class AxisSettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-axis-{Guid.NewGuid():N}.json");
    public void Dispose() => File.Delete(_path);

    [Theory]
    [InlineData(99.0, 5.0)]
    [InlineData(0.0, 0.5)]
    [InlineData(4.5, 4.5)]
    [InlineData(null, null)]
    public void VerticalSensitivityIsKeptWithinRange(double? saved, double? loaded)
    {
        SettingsStore.Save(_path, AppSettings.Default with
        {
            Translator = TranslatorSettings.Default with { VerticalSensitivity = saved },
        });
        Assert.Equal(loaded, SettingsStore.Load(_path).Translator.VerticalSensitivity);
    }
}

public sealed class TapSettingTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-tap-{Guid.NewGuid():N}.json");
    public void Dispose() => File.Delete(_path);

    [Fact]
    public void TapToClickDefaultsOnAndIsKept()
    {
        File.WriteAllText(_path, """{"Translator":{"NaturalScroll":true,"ScrollSpeed":1,"Up":0,"Down":1,"Left":2,"Right":3}}""");
        Assert.True(SettingsStore.Load(_path).TapToClick);
        SettingsStore.Save(_path, AppSettings.Default with { TapToClick = false });
        Assert.False(SettingsStore.Load(_path).TapToClick);
    }
}

public sealed class InertiaSettingTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-inertia-{Guid.NewGuid():N}.json");
    public void Dispose() => File.Delete(_path);

    [Fact]
    public void ScrollInertiaDefaultsOffAndIsKept()
    {
        Assert.False(AppSettings.Default.ScrollInertia);
        Assert.Equal(0.5, AppSettings.Default.ScrollInertiaStrength);
        SettingsStore.Save(_path, AppSettings.Default with { ScrollInertia = true, ScrollInertiaStrength = 0.3 });
        Assert.True(SettingsStore.Load(_path).ScrollInertia);
        Assert.Equal(0.3, SettingsStore.Load(_path).ScrollInertiaStrength);
    }
}
